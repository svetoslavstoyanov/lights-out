using System.Net;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Tests.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LightsOut.Api.Tests.Common.Security;

[Trait("Needs", "Docker")]
public class SecurityRecorderTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static readonly IPAddress Address = IPAddress.Parse("192.0.2.1");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private SecurityRecorder Recorder => database.Services.GetRequiredService<SecurityRecorder>();

    [Fact]
    public async Task ARecordIsSavedOnlyWithTheTransactionOfTheCaller()
    {
        var undone = TestDatabase.NewAccount();
        var kept = TestDatabase.NewAccount();
        await using (var data = database.Open())
        {
            data.Users.AddRange(undone, kept);
            await data.SaveChangesAsync(Cancel);
        }

        foreach (var account in new[] { undone, kept })
        {
            await using var data = database.Open();
            await using var transaction = await data.Database.BeginTransactionAsync(Cancel);
            Recorder.Add(data, SecurityRecordType.LoggedIn, Address, account.Id);
            await data.SaveChangesAsync(Cancel);
            if (account == kept)
            {
                await transaction.CommitAsync(Cancel);
            }
        }

        await using var after = database.Open();
        var record = await after.SecurityRecords.SingleAsync(
            one => one.AccountId == undone.Id || one.AccountId == kept.Id, Cancel);
        Assert.Equal((SecurityRecordType.LoggedIn, Address, kept.Id), (record.Type, record.IpAddress, record.AccountId));
    }

    // As for the emails to one address, where each request can come from another connection.
    [Fact]
    public async Task ALimitOfAnotherKeyIsRecordedOnceWithItsAccount()
    {
        var account = TestDatabase.NewAccount();
        await using var data = database.Open();
        data.Users.Add(account);
        await data.SaveChangesAsync(Cancel);
        var limit = new Limit(1, TimeSpan.FromHours(1), new StoppedClock(), Recorder);

        await limit.RecordRefusalAsync("A@EXAMPLE.COM", Address, account.Id);
        await limit.RecordRefusalAsync("A@EXAMPLE.COM", IPAddress.Parse("192.0.2.2"), account.Id);

        var record = await data.SecurityRecords.SingleAsync(one => one.AccountId == account.Id, Cancel);
        Assert.Equal((SecurityRecordType.LimitReached, Address), (record.Type, record.IpAddress));
    }
}
