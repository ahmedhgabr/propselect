using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace PropSelect.Api.Integration.Tests;

[Collection(nameof(ApiCollection))]
public sealed class BrokerTests(ApiFixture api)
{
    private static object Switches(bool plan = false, bool prices = false, bool link = false, bool ask = false, bool buyers = false) =>
        new { seePlan = plan, seePrices = prices, shareLink = link, askReservations = ask, seeBuyers = buyers };

    private sealed record Setup(Workspace Owner, Inventory X, Workspace Broker, Guid BrokerId)
    {
        public async Task AllowAsync(object switches) => Assert.Equal(HttpStatusCode.OK, await Owner.StatusAsync("PUT", $"/brokers/{BrokerId}/projects/{X.Project}", switches));
        public async Task<JsonElement> ProjectAsync() => (await Broker.GetAsync("/broker")).GetProperty("projects")[0];
        public async Task<JsonElement> UnitAsync() => (await Broker.GetAsync($"/broker/projects/{X.Project}")).GetProperty("units")[0];
        public async Task<JsonElement> PageAsync(string via) => await Owner.Http.GetFromJsonAsync<JsonElement>($"/api/v1/public/projects/{X.Slug}?via={via}");
        public async Task AskAsBuyerAsync(string via, string name, bool brokerNamed) => Assert.Equal(HttpStatusCode.Accepted, (await Owner.Http.PostAsJsonAsync($"/api/v1/public/projects/{X.Slug}/inquiries",
            new { submissionId = Guid.NewGuid(), type = "callback", fullName = name, phone = "01012345678", language = "ar", via, brokerNamed })).StatusCode);
    }

    private async Task<Setup> NewAsync(object switches)
    {
        var owner = await Workspace.RegisterAsync(api);
        var x = await owner.CreateInventoryAsync();
        var broker = await InviteAsync(owner, x, switches);
        return new(owner, x, broker, (await owner.GetAsync("/brokers")).GetProperty("brokers")[0].GetProperty("id").GetGuid());
    }

    private async Task<Workspace> InviteAsync(Workspace owner, Inventory x, object switches, string name = "Omar Broker")
    {
        var response = await owner.SendAsync("POST", "/brokers/invitations", new { email = Workspace.NewEmail(), projects = new[] { new { projectId = x.Project, switches } } });
        response.EnsureSuccessStatusCode();
        var token = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString();
        var http = Workspace.Browser(api);
        (await http.PostAsJsonAsync("/api/v1/account/invitation/accept", new { token, fullName = name, password = Workspace.Password })).EnsureSuccessStatusCode();
        return new(http, owner.Slug);
    }

    [Fact]
    public async Task A_broker_sees_only_the_projects_opened_to_them_and_nothing_of_the_team()
    {
        var s = await NewAsync(Switches(plan: true, prices: true, link: true, ask: true, buyers: true));
        var other = await s.Owner.CreateAsync("/projects", new { code = "P2", slug = $"q-{Guid.NewGuid():N}"[..20], nameEn = "Other", nameAr = "آخر", locationEn = "X", locationAr = "س", currency = "EGP", showPrices = true });
        await s.Owner.CreateAsync($"/buildings/{s.X.Building}/units", Workspace.UnitBody(s.X.Type, "HIDDEN", status: "notForSale"));
        await InviteAsync(s.Owner, s.X, Switches(plan: true), "Another Broker");

        foreach (var path in new[] { "/projects", $"/projects/{s.X.Project}", $"/buildings/{s.X.Building}", "/inquiries", "/inquiries/new-count", "/inquiries/people", "/overview", "/reservations", "/team", "/brokers", "/activity", "/brand", $"/projects/{s.X.Project}/links", $"/projects/{s.X.Project}/units.xlsx" })
            Assert.True(await s.Broker.StatusAsync("GET", path) == HttpStatusCode.Forbidden, path);
        foreach (var (method, path, body) in s.X.Requests(s.X.Type))
            Assert.True(await s.Broker.StatusAsync(method, path, body) == HttpStatusCode.Forbidden, $"{method} {path}");
        Assert.Equal(HttpStatusCode.NotFound, await s.Broker.StatusAsync("GET", $"/broker/projects/{other}"));
        Assert.Single((await s.Broker.GetAsync("/broker")).GetProperty("projects").EnumerateArray());
        var seen = (await s.Broker.GetAsync("/broker")).GetRawText() + (await s.Broker.GetAsync($"/broker/projects/{s.X.Project}")).GetRawText();
        Assert.DoesNotContain("HIDDEN", seen);
        Assert.DoesNotContain("Another Broker", seen);

        // Nor does the team's list mix them in, or hand them a role in it.
        Assert.Single((await s.Owner.GetAsync("/team")).GetProperty("members").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, await s.Owner.StatusAsync("PUT", $"/team/members/{s.BrokerId}/access", new { role = "administrator" }));
        Assert.Equal(HttpStatusCode.BadRequest, await s.Owner.StatusAsync("POST", "/team/invitations", new { email = Workspace.NewEmail(), role = "broker" }));
        Assert.DoesNotContain((await s.Owner.GetAsync("/reservations/people")).EnumerateArray(), p => p.GetProperty("name").GetString() == "Omar Broker");

        // A project that is taken offline disappears for them too.
        (await s.Owner.SendAsync("POST", $"/projects/{s.X.Project}/unpublish")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, await s.Broker.StatusAsync("GET", $"/broker/projects/{s.X.Project}"));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Availability_and_prices_are_separate(bool plan, bool prices)
    {
        var s = await NewAsync(Switches(plan, prices));
        var unit = await s.UnitAsync();
        Assert.Equal(plan ? "available" : null, unit.GetProperty("status").GetString());
        Assert.Equal(prices, unit.GetProperty("price").ValueKind == JsonValueKind.Number);
        Assert.Equal(prices ? 1 : 0, (await s.Broker.GetAsync($"/broker/projects/{s.X.Project}")).GetProperty("plans").GetArrayLength());
        await s.AllowAsync(Switches());
        Assert.Equal(HttpStatusCode.Forbidden, await s.Broker.StatusAsync("GET", $"/broker/projects/{s.X.Project}"));
        Assert.Equal(HttpStatusCode.OK, await s.Owner.StatusAsync("DELETE", $"/brokers/{s.BrokerId}/projects/{s.X.Project}"));
        Assert.Equal(HttpStatusCode.NotFound, await s.Broker.StatusAsync("GET", $"/broker/projects/{s.X.Project}"));
    }

    [Fact]
    public async Task Their_link_opens_a_chat_with_them_while_it_is_on()
    {
        var s = await NewAsync(Switches(link: true));
        Assert.Equal(JsonValueKind.Null, (await s.ProjectAsync()).GetProperty("linkCode").ValueKind); // No number yet.
        Assert.Equal(HttpStatusCode.BadRequest, await s.Broker.StatusAsync("PUT", "/broker/whatsapp", new { whatsApp = "12" }));
        Assert.Equal(HttpStatusCode.OK, await s.Broker.StatusAsync("PUT", "/broker/whatsapp", new { whatsApp = "01055555555" }));
        var code = (await s.ProjectAsync()).GetProperty("linkCode").GetString()!;
        Assert.Equal("+201055555555", (await s.PageAsync(code)).GetProperty("whatsApp").GetString());
        Assert.Equal(JsonValueKind.Null, (await s.PageAsync(code)).GetProperty("broker").ValueKind);

        await s.AskAsBuyerAsync(code, "Buyer one", brokerNamed: true); // The page never said so, and the switch is off.
        var request = (await s.Owner.GetAsync("/inquiries")).GetProperty("items")[0];
        Assert.Equal(("Omar Broker", true), (request.GetProperty("source").GetString(), request.GetProperty("byBroker").GetBoolean()));
        Assert.Empty((await s.Owner.GetAsync($"/projects/{s.X.Project}/links")).EnumerateArray()); // Not a link of the team's own.
        Assert.Empty((await s.Broker.GetAsync("/broker/buyers")).GetProperty("items").EnumerateArray());

        await s.AllowAsync(Switches());
        Assert.Equal(JsonValueKind.Null, (await s.PageAsync(code)).GetProperty("whatsApp").ValueKind);
        await s.AllowAsync(Switches(link: true));
        Assert.Equal(code, (await s.ProjectAsync()).GetProperty("linkCode").GetString()); // The same address works again.
        Assert.Equal(HttpStatusCode.OK, await s.Owner.StatusAsync("DELETE", $"/brokers/{s.BrokerId}"));
        Assert.Equal(JsonValueKind.Null, (await s.PageAsync(code)).GetProperty("whatsApp").ValueKind);
        Assert.Equal(HttpStatusCode.NotFound, await s.Broker.StatusAsync("GET", "/broker"));
        Assert.Equal("Omar Broker", (await s.Owner.GetAsync("/inquiries")).GetProperty("items")[0].GetProperty("source").GetString());
    }

    [Fact]
    public async Task They_see_only_buyers_who_were_told()
    {
        var s = await NewAsync(Switches(link: true));
        await s.Broker.SendAsync("PUT", "/broker/whatsapp", new { whatsApp = "01055555555" });
        var code = (await s.ProjectAsync()).GetProperty("linkCode").GetString()!;
        await s.AskAsBuyerAsync(code, "Before", brokerNamed: false);
        await s.AllowAsync(Switches(link: true, buyers: true));
        Assert.Equal("Omar Broker", (await s.PageAsync(code)).GetProperty("broker").GetString());
        await s.AskAsBuyerAsync(code, "Old page", brokerNamed: false);
        await s.AskAsBuyerAsync(code, "Told", brokerNamed: true);
        await s.AskAsBuyerAsync("", "Direct", brokerNamed: true);
        Assert.Equal("Told", (await s.Broker.GetAsync("/broker/buyers")).GetProperty("items").EnumerateArray().Single().GetProperty("fullName").GetString());
        await s.AllowAsync(Switches(link: true));
        Assert.Empty((await s.Broker.GetAsync("/broker/buyers")).GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task Asking_for_a_unit_holds_nothing_until_the_team_approves()
    {
        var s = await NewAsync(Switches(plan: true));
        Assert.Equal(HttpStatusCode.Forbidden, await s.Broker.StatusAsync("POST", $"/broker/units/{s.X.Unit}/ask", new { note = "For Mona" }));
        await s.AllowAsync(Switches(plan: true, ask: true));
        async Task AskAsync() => Assert.Equal(HttpStatusCode.OK, await s.Broker.StatusAsync("POST", $"/broker/units/{s.X.Unit}/ask", new { note = "For Mona" }));
        async Task<string?> StateAsync() => (await s.Broker.GetAsync("/broker")).GetProperty("asks")[0].GetProperty("state").GetString();
        await AskAsync();
        Assert.Equal(HttpStatusCode.Conflict, await s.Broker.StatusAsync("POST", $"/broker/units/{s.X.Unit}/ask", new { })); // Once is enough.
        Assert.Equal(("available", "waiting", 1), ((await s.Owner.UnitAsync(s.X)).GetProperty("status").GetString(), await StateAsync(), (await s.Owner.GetAsync("/reservations/ending-count")).GetProperty("count").GetInt32()));

        var ask = (await s.Owner.GetAsync("/reservations")).GetProperty("asks")[0];
        Assert.Equal(("Omar Broker", "For Mona"), (ask.GetProperty("brokerName").GetString(), ask.GetProperty("note").GetString()));
        Assert.Equal(HttpStatusCode.OK, await s.Owner.StatusAsync("POST", $"/reservations/asks/{ask.GetProperty("id").GetGuid()}/decline"));
        Assert.Equal("declined", await StateAsync());

        await AskAsync();
        ask = (await s.Owner.GetAsync("/reservations")).GetProperty("asks")[0];
        var me = (await s.Owner.GetAsync("/reservations/people"))[0].GetProperty("id").GetGuid();
        var body = new { holderId = me, endsOn = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(5), version = ask.GetProperty("version").GetString(), askId = ask.GetProperty("id").GetGuid() };
        Assert.Equal(HttpStatusCode.OK, await s.Owner.StatusAsync("PUT", $"/units/{s.X.Unit}/reservation", body));
        Assert.Equal("reserved", await StateAsync());
        Assert.Equal("Omar Broker", (await s.Owner.UnitAsync(s.X)).GetProperty("reservation").GetProperty("brokerName").GetString());
        Assert.Equal(HttpStatusCode.Conflict, await s.Broker.StatusAsync("POST", $"/broker/units/{s.X.Unit}/ask", new { }));

        Assert.Equal(HttpStatusCode.OK, await s.Owner.StatusAsync("POST", $"/units/{s.X.Unit}/release", new { version = (await s.Owner.UnitAsync(s.X)).GetProperty("version").GetString() }));
        Assert.Equal("ended", await StateAsync());
    }

    [Fact]
    public async Task Brokers_of_another_workspace_are_not_found()
    {
        var s = await NewAsync(Switches(plan: true, ask: true));
        Assert.Equal(HttpStatusCode.OK, await s.Broker.StatusAsync("POST", $"/broker/units/{s.X.Unit}/ask", new { }));
        var ask = (await s.Owner.GetAsync("/reservations")).GetProperty("asks")[0].GetProperty("id").GetGuid();
        var stranger = await NewAsync(Switches(plan: true, prices: true, link: true, ask: true, buyers: true));
        foreach (var (method, path, body) in new (string, string, object?)[]
        {
            ("PUT", $"/brokers/{s.BrokerId}/projects/{stranger.X.Project}", Switches()), ("PUT", $"/brokers/{stranger.BrokerId}/projects/{s.X.Project}", Switches()),
            ("PUT", $"/brokers/{s.BrokerId}/whatsapp", new { whatsApp = "01000000009" }), ("DELETE", $"/brokers/{s.BrokerId}", null), ("POST", $"/reservations/asks/{ask}/decline", null),
        }) Assert.True(await stranger.Owner.StatusAsync(method, path, body) == HttpStatusCode.NotFound, path);
        Assert.Equal(HttpStatusCode.BadRequest, await stranger.Owner.StatusAsync("POST", "/brokers/invitations", new { email = Workspace.NewEmail(), projects = new[] { new { projectId = s.X.Project, switches = Switches() } } }));
        foreach (var (method, path) in new[] { ("GET", $"/broker/projects/{s.X.Project}"), ("POST", $"/broker/units/{s.X.Unit}/ask"), ("DELETE", $"/broker/asks/{ask}") })
            Assert.True(await stranger.Broker.StatusAsync(method, path, method == "POST" ? new { } : null) == HttpStatusCode.NotFound, path);
    }
}
