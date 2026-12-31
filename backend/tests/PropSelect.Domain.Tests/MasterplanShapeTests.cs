using PropSelect.Domain.Common;
using PropSelect.Domain.Masterplans;

namespace PropSelect.Domain.Tests;

public class MasterplanShapeTests
{
    private static MasterplanShape Shape(params PlanPoint[] points) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), points);

    [Fact]
    public void Accepts_a_triangle_touching_the_edges() =>
        Assert.Equal(3, Shape(new(0, 0), new(1, 0), new(1, 1)).Points.Count);

    [Fact]
    public void Rejects_fewer_than_three_points() =>
        Assert.Throws<DomainException>(() => Shape(new(0, 0), new(1, 1)));

    [Theory]
    [InlineData(1.01)]
    [InlineData(-0.01)]
    [InlineData(double.NaN)]
    public void Rejects_points_outside_the_drawing(double x) =>
        Assert.Throws<DomainException>(() => Shape(new(0, 0), new(1, 0), new(x, 1)));
}
