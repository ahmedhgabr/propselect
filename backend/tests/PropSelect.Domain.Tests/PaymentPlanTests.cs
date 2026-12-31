using PropSelect.Domain.Common;
using PropSelect.Domain.Projects;

namespace PropSelect.Domain.Tests;

public class PaymentPlanTests
{
    private static PaymentPlan Plan(decimal percent, int years) => new(Guid.NewGuid(), Guid.NewGuid(), percent, years, 1);

    [Fact]
    public void Splits_price_into_down_payment_and_quarterly_instalments()
    {
        var quote = Plan(10, 8).Quote(6_400_000m);
        Assert.Equal(new PaymentQuote(640_000m, 32, 180_000m, 180_000m), quote);
    }

    [Theory]
    [InlineData(5_000_001, 7.5, 7)]
    [InlineData(1_234_567.89, 0, 3)]
    [InlineData(100, 33.33, 30)]
    public void Parts_always_add_up_to_the_price(decimal price, decimal percent, int years)
    {
        var q = Plan(percent, years).Quote(price);
        Assert.Equal(price, q.DownPayment + q.Installment * (q.InstallmentCount - 1) + q.FinalInstallment);
    }

    [Theory]
    [InlineData(-1, 5)]
    [InlineData(100, 5)]
    [InlineData(10, 0)]
    public void Rejects_impossible_terms(decimal percent, int years) =>
        Assert.Throws<DomainException>(() => Plan(percent, years));
}
