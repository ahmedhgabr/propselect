using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
using PropSelect.Application.Inventory;
using PropSelect.Domain.Inventory;
using PropSelect.Domain.Projects;

namespace PropSelect.Application.Imports;

public sealed partial class UnitImportService
{
    /// <summary>An example list that imports without problems, and a sheet that explains every column.</summary>
    public async Task<UnitFile> TemplateAsync(Guid projectId, bool arabic, CancellationToken ct)
    {
        context.DemandImport();
        var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(p => p.Id == projectId, ct) ?? throw new NotFoundException();
        var plans = await db.PricedPlansAsync(projectId, ct);
        var zoneHeader = ZoneHeader(project, arabic);
        string Say(string en, string ar) => arabic ? ar : en;

        List<IReadOnlyList<object?>> rows = [HeaderRow(zoneHeader, plans, arabic)];
        var (flat, studio, villa) = (Say("Two-bedroom apartment", "شقة غرفتين"), Say("Studio", "استوديو"), Say("Villa", "فيلا"));
        // Names that nobody uses, so a row left in by mistake can't change a real unit.
        var (building, home) = (Say("Example building", "مبنى تجريبي"), Say("Example villa", "فيلا تجريبية"));
        void Add(string name, string number, int? floor, string type, decimal area, int bedrooms, int bathrooms, decimal? price, UnitStatus status, Finishing? finishing) =>
            rows.Add([name, .. zoneHeader is null ? Array.Empty<object?>() : ["1"], number, floor, type, area, bedrooms, bathrooms, price, UnitSheet.Status(status, arabic), UnitSheet.FinishingName(finishing, arabic), .. plans.Select(_ => (object?)price)]);
        Add(building, "G01", 0, flat, 110, 2, 2, 3_500_000, UnitStatus.Available, Finishing.FullyFinished);
        Add(building, "G02", 0, studio, 60.5m, 1, 1, 1_900_000, UnitStatus.Sold, Finishing.FullyFinished);
        Add(building, "101", 1, flat, 110, 2, 2, 3_600_000, UnitStatus.Reserved, Finishing.FullyFinished);
        Add(building, "102", 1, studio, 60.5m, 1, 1, null, UnitStatus.Available, null);
        Add(home, "1", null, villa, 280, 4, 4, 12_000_000, UnitStatus.Available, Finishing.SemiFinished);

        var (always, added, never) = (Say("Always", "دائمًا"), Say("For new units", "للوحدات الجديدة"), Say("No", "لا"));
        string Values<T>(Func<T, string?> name) where T : struct, Enum => string.Join(Say(", ", "، "), Enum.GetValues<T>().Select(name));
        List<IReadOnlyList<object?>> guide =
        [
            [Say("Column", "العمود"), Say("Needed?", "مطلوب؟"), Say("What to write", "ماذا تكتب")],
            [UnitSheet.Header(UnitField.Building, arabic), always, Say("The building’s code or name, the same on every row of that building. New buildings are created after you confirm them.", "كود المبنى أو اسمه، بالكتابة نفسها في كل صفوف المبنى. تُنشأ المباني الجديدة بعد موافقتك.")],
            .. zoneHeader is null ? Array.Empty<IReadOnlyList<object?>>() : [[zoneHeader, never, Say("Where the building belongs, the same on every row of that building.", "التقسيم الذي يتبعه المبنى، بالكتابة نفسها في كل صفوف المبنى.")]],
            [UnitSheet.Header(UnitField.Number, arabic), always, Say("The unit’s number, only once in each building. Letters, digits and hyphens.", "رقم الوحدة، مرة واحدة فقط في كل مبنى. حروف إنجليزية وأرقام وشرطات.")],
            [UnitSheet.Header(UnitField.Floor, arabic), added, Say("0 or “Ground” for the ground floor, then 1, 2, 3. Use -1 for the basement. Leave it empty for a villa.", "0 أو «الأرضي» للدور الأرضي، ثم 1 و2 و3. اكتب -1 للبدروم. اتركه فارغًا للفيلا.")],
            [UnitSheet.Header(UnitField.Type, arabic), added, Say("Units with the same floor plan share a type. New types are created after you confirm them.", "الوحدات ذات المسقط نفسه لها نوع واحد. تُنشأ الأنواع الجديدة بعد موافقتك.")],
            [UnitSheet.Header(UnitField.Area, arabic), added, Say("In square metres, only the number.", "بالمتر المربع، الرقم فقط.")],
            [UnitSheet.Header(UnitField.Bedrooms, arabic), added, Say("A whole number. 0 is fine.", "رقم صحيح. يمكن كتابة 0.")],
            [UnitSheet.Header(UnitField.Bathrooms, arabic), added, Say("A whole number. 0 is fine.", "رقم صحيح. يمكن كتابة 0.")],
            [UnitSheet.Header(UnitField.Price, arabic), never, Say($"In {project.CurrencyCode}, only the number. Empty shows “Price on request”.", $"بعملة {project.CurrencyCode}، الرقم فقط. الخلية الفارغة تظهر «السعر عند الطلب».")],
            [UnitSheet.Header(UnitField.Status, arabic), added, Say("One of: ", "واحدة من: ") + Values<UnitStatus>(s => UnitSheet.Status(s, arabic))],
            [UnitSheet.Header(UnitField.Finishing, arabic), never, Say("Empty, or one of: ", "فارغ، أو واحدة من: ") + Values<Finishing>(f => UnitSheet.FinishingName(f, arabic))],
            .. plans.Select(p => (IReadOnlyList<object?>)[UnitSheet.PlanHeader(p, arabic), never, Say("The unit’s price on this payment plan. Empty means the unit isn’t offered on it.", "سعر الوحدة على نظام السداد هذا. الخلية الفارغة تعني أن الوحدة غير متاحة عليه.")]),
            [],
            [Say("Good to know", "معلومات مفيدة")],
            [null, null, Say("Write one row for each unit. Replace the example rows with your own.", "اكتب صفًا واحدًا لكل وحدة، واستبدل الصفوف التجريبية بوحداتك.")],
            [null, null, Say("Columns can be in any order.", "يمكن ترتيب الأعمدة بأي شكل.")],
            [null, null, Say("New buildings are added in the order they first appear here. The masterplan asks for them in that order.", "تُضاف المباني الجديدة بترتيب ظهورها هنا، ويطلبها المخطط العام بالترتيب نفسه.")],
            [null, null, Say($"One file holds up to {MaxRows:N0} units. Split a longer list into several files.", $"يتسع الملف الواحد لعدد {MaxRows:N0} وحدة. قسّم القائمة الأطول على عدة ملفات.")],
        ];
        return new($"{project.Code}-units-template.xlsx", spreadsheets.Write([new(Say("Units", "الوحدات"), rows), new(Say("Guide", "الشرح"), guide, [24, 18, 90])], arabic));
    }
}
