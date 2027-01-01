using System.Reflection;
using System.Text.RegularExpressions;
using ArchUnitNET.Domain;
using ArchUnitNET.Fluent;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnitV3;
using LightsOut.Api.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace LightsOut.Api.Tests.Architecture;

/// <summary>
/// Rules 1 to 4 of specs/004-technical-cleanup/contracts/structure.md. They read the compiled code, so
/// they do not see a table that is named only in SQL, nor a constant of another class. Program.cs, which
/// puts everything together, is not checked. A rule without any types to check fails.
/// </summary>
public partial class StructureTests
{
    private const string NotYet = "The API gets this structure in T011 to T018 of 004-technical-cleanup. T019 turns this on.";
    private const string Common = "LightsOut.Api.Common";
    private const string CommonSecurity = Common + ".Security";
    private const string Data = "LightsOut.Api.Data";

    private static readonly System.Reflection.Assembly Api = typeof(Program).Assembly;
    private static readonly ArchUnitNET.Domain.Architecture Code = new ArchLoader().LoadAssembly(Api).Build();

    /// <summary>Each class with a table, wherever it is.</summary>
    private static readonly string[] Entities =
        [.. typeof(AppDbContext).GetProperties()
            .Select(property => property.PropertyType)
            .Where(type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(DbSet<>))
            .Select(type => type.GenericTypeArguments[0])
            .Where(type => type.Assembly == Api)
            .Select(type => type.FullName!)];

    /// <summary>Such as <c>LightsOut.Api.Features.Accounts</c>.</summary>
    private static readonly string[] Features =
        [.. Code.Types.Select(type => FeatureOf(type.Namespace.FullName)).OfType<string>().Distinct()];

    [Fact(Skip = NotYet)]
    public void Rule1AFeatureUsesAnotherOnlyThroughItsContracts()
    {
        Assert.True(Features.Length > 1, "Rule 1 found no features to compare.");
        Assert.Multiple([.. Features.Select<string, Action>(feature => () =>
            Types().That().FollowCustomPredicate(
                    type => FeatureOf(type.Namespace.FullName) is { } other && other != feature, "are in another feature")
                .Should().NotDependOnAny(Types().That().FollowCustomPredicate(
                    type => IsIn(type, feature) && !IsIn(type, feature + ".Contracts"), $"are inside {feature}"))
                .Because("rule 1 says that a feature uses another only through its Contracts folder")
                .Check(Code))]);
    }

    [Fact(Skip = NotYet)]
    public void Rule2OnlyRepositoriesUseTheDatabaseContext() =>
        Types().That().FollowCustomPredicate(
                type => !IsInRepositories(type) && !IsIn(type, Data) && !IsIn(type, CommonSecurity),
                "are in no Repositories folder")
            .Should().NotDependOnAny(typeof(AppDbContext))
            .Because("rule 2 says that only the repositories of a feature use the database context")
            .Check(Code);

    [Fact(Skip = NotYet)]
    public void Rule2OnlyTheRepositoriesOfAFeatureUseItsEntities()
    {
        Assert.True(Entities.Length > 0, "Rule 2 found no entities.");
        Assert.Multiple([.. Entities.Select<string, Action>(entity => () =>
        {
            // Without a feature, such as an entity that is in the wrong place, it belongs to Common/Security.
            var owner = FeatureOf(entity) is { } feature ? feature + ".Repositories" : CommonSecurity;
            Types().That().FollowCustomPredicate(
                    type => !IsIn(type, owner) && !IsIn(type, Data) && !IsEntity(type), $"are outside {owner}")
                .Should().NotDependOnAny(Types().That().HaveFullName(entity))
                .Because("rule 2 says that only the repositories of a feature use its entities")
                .Check(Code);
        })]);
    }

    [Fact(Skip = NotYet)]
    public void Rule3CommonUsesNoFeature() =>
        Types().That().FollowCustomPredicate(type => IsIn(type, Common), "are in Common")
            .Should().NotDependOnAny(Types().That().FollowCustomPredicate(
                type => FeatureOf(type.Namespace.FullName) is not null, "are in a feature"))
            .Because("rule 3 says that Common uses no feature")
            .Check(Code);

    [Fact(Skip = NotYet)]
    public void Rule4ControllersUseNoRepositoryAndNoDatabase()
    {
        // ASP.NET Core accepts both as a controller.
        var controllers = Api.GetTypes()
            .Where(type => typeof(ControllerBase).IsAssignableFrom(type)
                || type.Name.EndsWith("Controller", StringComparison.Ordinal))
            .Select(type => type.FullName!)
            .ToHashSet();
        Assert.True(controllers.Count > 0, "Rule 4 found no controllers.");
        Types().That().FollowCustomPredicate(type => controllers.Contains(type.FullName), "are controllers")
            .Should().NotDependOnAny(Types().That().FollowCustomPredicate(
                type => IsInRepositories(type) || IsIn(type, Data) || IsEntity(type), "are repositories or the database"))
            .Because("rule 4 says that controllers use services, never repositories or the database")
            .Check(Code);
    }

    private static bool IsIn(IType type, string folder) =>
        $"{type.Namespace.FullName}.".StartsWith($"{folder}.", StringComparison.Ordinal);

    private static bool IsInRepositories(IType type) =>
        FeatureOf(type.Namespace.FullName) is { } feature && IsIn(type, feature + ".Repositories");

    private static bool IsEntity(IType type) => Entities.Contains(type.FullName);

    private static string? FeatureOf(string name) => Feature().Match(name) is { Success: true } found ? found.Value : null;

    [GeneratedRegex(@"^LightsOut\.Api\.Features\.\w+")]
    private static partial Regex Feature();
}
