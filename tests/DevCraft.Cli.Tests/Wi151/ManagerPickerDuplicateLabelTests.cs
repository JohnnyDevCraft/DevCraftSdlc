using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using DevCraft.Cli.Menus;
using DevCraft.Cli.Settings;
using DevCraft.Cli.Tests.Beta12;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain.ManagerSync;

namespace DevCraft.Cli.Tests.Wi151;

/// <summary>
/// Code review S1 (WI-151, iteration 2): the retry and resend pickers keyed their choices by label, and two held records (or
/// two Projects) with the same label made <c>ToDictionary</c> throw and the CLI exit. Every picker now offers distinct labels
/// and maps the chosen one back to its own record or Project.
/// </summary>
public sealed class ManagerPickerDuplicateLabelTests
{
    private static readonly Guid ShopId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid OtherShopId = Guid.Parse("88888888-8888-8888-8888-888888888888");
    private static readonly Guid FirstSpecId = Guid.Parse("aaaaaaaa-1111-1111-1111-111111111111");
    private static readonly Guid SecondSpecId = Guid.Parse("bbbbbbbb-2222-2222-2222-222222222222");

    private static string Json(object value) => JsonSerializer.Serialize(value, DevCraftApiClient.Json);

    private static ManagerHeldItemView Spec(Guid id, Guid projectId) =>
        new(ManagerSyncEntityType.FeatureDocs, id, "Spec", projectId, "Shop", "Manager refused this record.", ManagerHoldKind.Rejected, 3, null);

    [Fact]
    public void DistinctLabelsKeepUniqueOnesAndMarkCollisionsWithTheirKey()
    {
        List<string> labels = DistinctChoiceLabels.Make(
            [("Spec", "aaaaaaaa-1"), ("Spec", "bbbbbbbb-2"), ("Plan", "cccccccc-3"), ("Back", "dddddddd-4")], reserved: ["Back"]);

        Assert.Equal(["Spec [aaaaaaaa]", "Spec [bbbbbbbb]", "Plan", "Back [dddddddd]"], labels);
    }

    [Fact]
    public void DistinctLabelsStayDistinctWhenShortKeysAlsoCollide()
    {
        List<string> labels = DistinctChoiceLabels.Make([("Spec", "aaaaaaaa-1"), ("Spec", "aaaaaaaa-2"), ("Spec", "aaaaaaaa-2")]);

        Assert.Equal(3, labels.Distinct(StringComparer.Ordinal).Count());
        Assert.All(labels, l => Assert.StartsWith("Spec [aaaaaaaa", l, StringComparison.Ordinal));
    }

    [Fact]
    public void RetryOneWithTwoIdenticalLabelsRetriesTheChosenRecord()
    {
        ManagerHeldItemView first = Spec(FirstSpecId, ShopId);
        ManagerHeldItemView second = Spec(SecondSpecId, ShopId);
        Assert.Equal(ManagerHeldScreen.Label(first), ManagerHeldScreen.Label(second));
        var api = new FakeApi()
            .On("GET", "/api/manager/held*", _ => (HttpStatusCode.OK, Json(new ManagerHeldPageView([first, second], null, 2))))
            .On("POST", "/api/manager/held/retry", new ManagerActionCountResponse(true, 1));
        string secondLabel = ManagerHeldScreen.Label(second) + " [bbbbbbbb]";
        var console = new FakeConsoleInteraction([], [ManagerHeldScreen.RetryOne, secondLabel, "Yes", ManagerHeldScreen.Back]);

        new ManagerHeldScreen(CliSessions.Create(api, console)).Run();

        IReadOnlyList<string> offered = console.SelectChoices[console.SelectTitles.IndexOf("Retry which record?")];
        Assert.Equal(offered.Count, offered.Distinct(StringComparer.Ordinal).Count());
        var body = JsonNode.Parse(Assert.Single(api.Sent("POST", "/api/manager/held/retry")).Body!)!;
        Assert.Equal(SecondSpecId.ToString(), body["sourceId"]!.GetValue<string>());
    }

    [Fact]
    public void RetryProjectWithTwoProjectsOfTheSameNameRetriesTheChosenProject()
    {
        var api = new FakeApi()
            .On("GET", "/api/manager/held*", _ => (HttpStatusCode.OK, Json(new ManagerHeldPageView([Spec(FirstSpecId, ShopId), Spec(SecondSpecId, OtherShopId)], null, 2))))
            .On("POST", "/api/manager/held/retry", new ManagerActionCountResponse(true, 1));
        var console = new FakeConsoleInteraction([], [ManagerHeldScreen.RetryProject, "Shop [88888888]", "Yes", ManagerHeldScreen.Back]);

        new ManagerHeldScreen(CliSessions.Create(api, console)).Run();

        var body = JsonNode.Parse(Assert.Single(api.Sent("POST", "/api/manager/held/retry")).Body!)!;
        Assert.Equal(("Project", OtherShopId.ToString()), (body["scope"]!.GetValue<string>(), body["projectId"]!.GetValue<string>()));
    }

    [Fact]
    public void ResendProjectWithTwoProjectsOfTheSameNameResendsTheChosenProject()
    {
        var api = new FakeApi()
            .On("GET", "/api/manager/completeness", new ManagerCompletenessView([],
                [new ManagerCompletenessRowView(null, ShopId, "Shop", 6, 0, 1, 0), new ManagerCompletenessRowView(null, OtherShopId, "Shop", 2, 0, 0, 0)]))
            .On("POST", "/api/manager/resend", new ManagerActionCountResponse(true, 2));
        var console = new FakeConsoleInteraction([], [ManagerResendScreen.ProjectChoice, "Shop [88888888]", "Yes", ManagerResendScreen.Back]);

        new ManagerResendScreen(CliSessions.Create(api, console)).Run();

        var body = JsonNode.Parse(Assert.Single(api.Sent("POST", "/api/manager/resend")).Body!)!;
        Assert.Equal(OtherShopId.ToString(), body["projectId"]!.GetValue<string>());
        Assert.Contains("Resend every record of Shop [88888888]?", console.SelectTitles);
    }
}
