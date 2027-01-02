using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace PropSelect.Api.Integration.Tests;

[Collection(nameof(ApiCollection))]
public sealed class FollowUpTests(ApiFixture api)
{
    private static DateOnly Day(int fromNow) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, "Africa/Cairo")).AddDays(fromNow);
    private static async Task<JsonElement[]> ListAsync(Workspace w, string query = "") => [.. (await w.GetAsync("/inquiries" + query)).GetProperty("items").EnumerateArray()];
    private static async Task<Guid> MeAsync(Workspace w) => (await w.GetAsync("/inquiries/people")).EnumerateArray().Single(p => p.GetProperty("isYou").GetBoolean()).GetProperty("id").GetGuid();

    private static async Task AskAsync(Workspace w, string slug, string name, string phone, string? unit = null, string? via = null, object[]? units = null) =>
        (await w.Http.PostAsJsonAsync($"/api/v1/public/projects/{slug}/inquiries", new { submissionId = Guid.NewGuid(), type = "callback", fullName = name, phone, language = "en", buildingCode = unit is null ? null : "B1", unitNumber = unit, via, units }))
            .EnsureSuccessStatusCode();

    [Fact]
    public async Task A_request_gets_an_owner_a_note_and_a_day_and_can_be_found_again()
    {
        var owner = await Workspace.RegisterAsync(api);
        var x = await owner.CreateInventoryAsync();
        var seller = await owner.JoinAsync(api, "salesManager");
        var viewer = await owner.JoinAsync(api, "viewer");
        await AskAsync(owner, x.Slug, "Mona Salem", "01099998888");
        var mona = (await ListAsync(owner)).Single(i => i.GetProperty("fullName").GetString() == "Mona Salem");
        var (id, version, me) = (mona.GetProperty("id").GetGuid(), mona.GetProperty("version").GetString(), await MeAsync(seller));
        Task<HttpStatusCode> FollowAsync(Workspace by, object body) => by.StatusAsync("PUT", $"/inquiries/{id}/follow-up", body);

        // Someone who can't open requests can't answer them either, and a day must still come.
        Assert.Equal(HttpStatusCode.BadRequest, await FollowAsync(owner, new { ownerId = Guid.NewGuid(), version }));
        Assert.Equal(HttpStatusCode.BadRequest, await FollowAsync(owner, new { followUpOn = Day(-1), version }));
        Assert.Equal(HttpStatusCode.Forbidden, await FollowAsync(viewer, new { version }));
        Assert.Equal(2, (await owner.GetAsync("/inquiries/people")).GetArrayLength());

        Assert.Equal(HttpStatusCode.OK, await FollowAsync(owner, new { ownerId = me, note = "Wants a garden", followUpOn = Day(0), version }));
        // A colleague who still has the page from before doesn't replace the note unseen.
        Assert.Equal(HttpStatusCode.Conflict, await FollowAsync(seller, new { ownerId = me, note = "Other", version }));

        foreach (var query in new[] { "?mine=true", "?due=true", "?find=salem", "?find=garden", "?find=0109999", "?find=%D9%A0%D9%A1%D9%A0%D9%A9%D9%A9%D9%A9%D9%A9", "?find=%2B20%20109999" })
            Assert.Equal("Mona Salem", Assert.Single(await ListAsync(seller, query)).GetProperty("fullName").GetString());
        Assert.Empty(await ListAsync(owner, "?mine=true"));
        Assert.Empty(await ListAsync(owner, "?find=nobody"));
        Assert.Equal(x.Inquiry, Assert.Single(await ListAsync(owner, "?find=101")).GetProperty("id").GetGuid());
        var shown = Assert.Single(await ListAsync(seller, "?mine=true"));
        Assert.Equal(("Test salesManager", "Wants a garden", false), (shown.GetProperty("ownerName").GetString(), shown.GetProperty("note").GetString(), shown.GetProperty("ownerLeft").GetBoolean()));
        Assert.Equal((1, 0), ((await seller.GetAsync("/inquiries/new-count")).GetProperty("due").GetInt32(), (await owner.GetAsync("/inquiries/new-count")).GetProperty("due").GetInt32()));

        Assert.Equal((2, 2), ((await seller.GetAsync("/inquiries/new-count")).GetProperty("count").GetInt32(), (await seller.GetAsync("/inquiries/new-count")).GetProperty("attention").GetInt32()));

        // Notes may describe a buyer, so the history leaves them out. A closed request is no longer due.
        Assert.DoesNotContain("garden", (await owner.GetAsync("/activity")).GetRawText());
        Assert.Equal(HttpStatusCode.OK, await seller.StatusAsync("PUT", $"/inquiries/{id}/status", new { status = "closed" }));
        Assert.Empty(await ListAsync(seller, "?due=true"));
    }

    [Fact]
    public async Task The_overview_counts_units_their_value_and_where_requests_came_from()
    {
        var w = await Workspace.RegisterAsync(api);
        var x = await w.CreateInventoryAsync();
        await w.CreateAsync($"/buildings/{x.Building}/units", Workspace.UnitBody(x.Type, "102", status: "sold"));
        await w.CreateAsync($"/buildings/{x.Building}/units", Workspace.UnitBody(x.Type, "103", status: "sold"));
        var link = await w.SendAsync("POST", $"/projects/{x.Project}/links", new { name = "Summer fair" });
        var code = (await w.GetAsync($"/projects/{x.Project}/links")).EnumerateArray().Single().GetProperty("code").GetString();
        link.EnsureSuccessStatusCode();
        var before = (await w.GetAsync("/overview")).GetProperty("requests").GetProperty("mostAsked").EnumerateArray().Sum(u => u.GetProperty("requests").GetInt32());
        await AskAsync(w, x.Slug, "A", "01011112222", "101", code);
        await AskAsync(w, x.Slug, "B", "01011112223", null, code, [new { buildingCode = "B1", number = "101" }, new { buildingCode = "B1", number = "102" }]);

        var o = await w.GetAsync("/overview");
        var stock = o.GetProperty("stock").EnumerateArray().ToDictionary(s => s.GetProperty("status").GetString()!, s => s);
        Assert.Equal((1, 2), (stock["available"].GetProperty("units").GetInt32(), stock["sold"].GetProperty("units").GetInt32()));
        Assert.Equal(2 * stock["available"].GetProperty("value").GetDecimal(), stock["sold"].GetProperty("value").GetDecimal());
        var requests = o.GetProperty("requests");
        Assert.Equal(12, requests.GetProperty("weeks").GetArrayLength());
        var source = requests.GetProperty("sources").EnumerateArray().Single(s => s.GetProperty("source").GetString() == "Summer fair");
        Assert.Equal(2, source.GetProperty("weeks")[11].GetInt32());
        var most = requests.GetProperty("mostAsked").EnumerateArray().ToList();
        Assert.Equal((before + 3, "101"), (most.Sum(u => u.GetProperty("requests").GetInt32()), most[0].GetProperty("number").GetString()));

        // A viewer sees the units, and nothing about requests. Another workspace sees none of it.
        Assert.Equal(JsonValueKind.Null, (await (await w.JoinAsync(api, "viewer")).GetAsync("/overview")).GetProperty("requests").ValueKind);
        Assert.Equal(0, (await (await Workspace.RegisterAsync(api)).GetAsync("/overview")).GetProperty("stock").GetArrayLength());
    }
}
