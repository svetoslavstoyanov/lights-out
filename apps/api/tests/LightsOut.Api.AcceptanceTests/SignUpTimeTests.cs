using System.Collections.Concurrent;
using System.Diagnostics;
using LightsOut.Api.AcceptanceTests.Support;

namespace LightsOut.Api.AcceptanceTests;

/// <summary>
/// 002 FR-011: the time of a sign-up does not show whether its address has an account. Times over a
/// network vary too much for a limit in milliseconds, so these tests compare the work: the queries, by
/// their number, and the hash of the password, which takes far longer than all queries together.
/// </summary>
[Collection(nameof(Timing))]
[Trait("Needs", "Docker")]
public class SignUpTimeTests(TestServices services)
{
    private static readonly string[] Kinds = ["new", "unconfirmed", "confirmed"];

    [Fact(DisplayName = "002 FR-011 a sign-up sends as many queries for a new, an unconfirmed and a confirmed address")]
    public async Task ASignUpSendsAsManyQueriesForEveryAddress()
    {
        await using var host = await services.StartHostAsync(new Dictionary<string, string> { ["LIMIT_OTHER_EMAILS_PER_ADDRESS"] = "100" });
        var queries = new ConcurrentDictionary<string, int>();
        // Npgsql tells of every command that it sends. The email of a sign-up has the same trace ID, but
        // its queries are not part of the request.
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == "Npgsql",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = query =>
            {
                var root = query;
                while (root.Parent is { } parent)
                {
                    root = parent;
                }

                if (root.OperationName == "Microsoft.AspNetCore.Hosting.HttpRequestIn"
                    && query.TagObjects.Any(tag => tag.Key is "db.query.text" or "db.statement"))
                {
                    queries.AddOrUpdate(query.TraceId.ToString(), 1, (_, count) => count + 1);
                }
            },
        };
        ActivitySource.AddActivityListener(listener);
        var counts = new List<(string Kind, int Count)>();

        foreach (var kind in Kinds)
        {
            var address = await AddressAsync(host, kind);
            var traceId = (await SignUpAsync(host, address)).TraceId;
            counts.Add((kind, queries[traceId]));
        }

        // At least the locks of the name and the address, the account, the name and what is saved.
        Assert.True(counts[0].Count >= 5, $"only {counts[0].Count} queries were seen");
        Assert.All(counts, one => Assert.Equal((one.Kind, counts[0].Count), one));
    }

    // The shortest of many is the work itself, because other programs can only add to it. They take turns,
    // so a busy computer slows all of them down.
    [Fact(DisplayName = "002 FR-011 a sign-up hashes the password for every address")]
    public async Task ASignUpHashesThePasswordForEveryAddress()
    {
        await using var host = await services.StartHostAsync(new Dictionary<string, string> { ["LIMIT_OTHER_EMAILS_PER_ADDRESS"] = "100" });
        var addresses = new Dictionary<string, string>();
        foreach (var kind in Kinds)
        {
            addresses[kind] = await AddressAsync(host, kind);
        }

        var shortest = Kinds.ToDictionary(kind => kind, _ => TimeSpan.MaxValue);
        for (var turn = 0; turn < 20; turn++)
        {
            foreach (var kind in Kinds)
            {
                // The one that signs up with a new address makes an account, so it is another one each time.
                var address = kind == "new" ? TestData.NewEmail() : addresses[kind];
                var watch = Stopwatch.StartNew();
                await SignUpAsync(host, address);
                shortest[kind] = watch.Elapsed < shortest[kind] ? watch.Elapsed : shortest[kind];
            }
        }

        var longest = shortest.Values.Max();
        Assert.All(shortest, one => Assert.True(
            one.Value > longest / 2, $"{one.Key}: {one.Value.TotalMilliseconds} ms, but the longest is {longest.TotalMilliseconds} ms"));
    }

    private static async Task<string> AddressAsync(TestHost host, string kind)
    {
        var details = SignUpDetails.New();
        if (kind == "unconfirmed")
        {
            await host.SignUpAndWaitForEmailAsync(details);
        }
        else if (kind == "confirmed")
        {
            await host.ConfirmedPlayerAsync(details);
        }

        return details.Email;
    }

    private static async Task<RawAnswer> SignUpAsync(TestHost host, string address)
    {
        using var client = host.Connect();
        var answer = await client.SendRawAsync(
            "POST", "/api/v1/accounts", SignUpCalls.Request(SignUpDetails.New(address)).ToJsonString());
        Assert.Equal(202, answer.Status);
        return answer;
    }
}
