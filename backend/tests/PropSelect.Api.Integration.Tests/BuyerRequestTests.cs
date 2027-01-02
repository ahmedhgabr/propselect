using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace PropSelect.Api.Integration.Tests;

[Collection(nameof(ApiCollection))]
public sealed class BuyerRequestTests(ApiFixture api)
{
    private static Task<HttpResponseMessage> AskAsync(Workspace w, Inventory x, object extra)
    {
        var body = JsonSerializer.SerializeToNode(new { submissionId = Guid.NewGuid(), type = "callback", fullName = "Mona", phone = "01012345678", language = "ar" })!.AsObject();
        foreach (var (name, value) in JsonSerializer.SerializeToNode(extra)!.AsObject().ToList()) body[name] = value?.DeepClone();
        return w.Http.PostAsJsonAsync($"/api/v1/public/projects/{x.Slug}/inquiries", body);
    }

    private static async Task<JsonElement> LatestAsync(Workspace w) => (await w.GetAsync("/inquiries")).GetProperty("items")[0];

    [Fact]
    public async Task A_request_can_carry_the_buyers_own_list()
    {
        var w = await Workspace.RegisterAsync(api);
        var x = await w.CreateInventoryAsync();
        await w.CreateAsync($"/buildings/{x.Building}/units", Workspace.UnitBody(x.Type, "102"));
        await w.CreateAsync($"/buildings/{x.Building}/units", Workspace.UnitBody(x.Type, "103", status: "notForSale"));
        object Unit(string number, string building = "B1") => new { buildingCode = building, number };

        // Units that are hidden or unknown by now don't stop the request.
        var sent = await AskAsync(w, x, new { units = new[] { Unit("102"), Unit("101"), Unit("101"), Unit("103"), Unit("101", "B9") } });
        Assert.Equal(HttpStatusCode.Accepted, sent.StatusCode);
        var item = await LatestAsync(w);
        Assert.Equal("B1 101, B1 102", string.Join(", ", item.GetProperty("units").EnumerateArray().Select(u => $"{u.GetProperty("buildingCode").GetString()} {u.GetProperty("number").GetString()}")));
        Assert.Equal(JsonValueKind.Null, item.GetProperty("unitNumber").ValueKind);

        Assert.Equal(HttpStatusCode.BadRequest, (await AskAsync(w, x, new { units = Enumerable.Range(0, 21).Select(i => Unit($"{i}")) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AskAsync(w, x, new { units = new object?[] { null } })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, await w.StatusAsync("DELETE", $"/inquiries/{item.GetProperty("id").GetGuid()}"));
    }
}
