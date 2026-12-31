using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Privacy;

namespace PropSelect.Application.Privacy;

public sealed record PrivacyInput(string? PolicyUrl, int? KeepInquiriesMonths);

public sealed class PrivacyService(IAppDb db, ITenantContext context)
{
    public async Task<PrivacyInput> GetAsync(CancellationToken ct)
    {
        context.Demand(Permission.ManagePrivacy);
        var p = await db.PrivacySettings.AsNoTracking().SingleOrDefaultAsync(ct);
        return new(p?.PolicyUrl, p?.KeepInquiriesMonths);
    }

    public async Task ChangeAsync(PrivacyInput input, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManagePrivacy);
        var url = string.IsNullOrWhiteSpace(input.PolicyUrl) ? null : input.PolicyUrl.Trim();
        new Check()
            .That("policyUrl", url is null || (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == "https"), "httpsNeeded")
            .That("policyUrl", url is not { Length: > 300 }, "tooLong")
            .That("keepInquiriesMonths", input.KeepInquiriesMonths is not { } m || PrivacySettings.AllowedMonths.Contains(m)).Throw();
        var settings = await db.PrivacySettings.SingleOrDefaultAsync(ct);
        if (settings is null) db.PrivacySettings.Add(settings = new PrivacySettings(tenantId));
        settings.Change(url, input.KeepInquiriesMonths);
        await db.SaveAsync(ct);
    }
}
