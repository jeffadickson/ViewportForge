using System.Numerics;
using CsCheck;
using ViewportForge.Core;
using Xunit;

public class ValidationTests
{
    [Fact] public void EveryPrimitiveFieldRejectsNonfiniteAndOutOfContractInputs()
    {
        foreach (var shape in new[] { Primitive.Rectangle(1, 2, 3, 4, Vector4.One, new(0, 0, 10, 10)),
            Primitive.Circle(4, 4, 2, Vector4.One, new(0, 0, 10, 10)), Primitive.Line(1, 2, 3, 4, 2, Vector4.One, new(0, 0, 10, 10)) })
        {
            foreach (var invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 8193f, -8193f })
                for (var component = 0; component < 4; component++)
                {
                    var geometry = shape.Geometry; geometry[component] = invalid;
                    Assert.False(new Primitive(geometry, shape.Clip, shape.Color, shape.Parameters).IsValid);
                    var clip = shape.Clip; clip[component] = invalid;
                    Assert.False(new Primitive(shape.Geometry, clip, shape.Color, shape.Parameters).IsValid);
                }
            foreach (var invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -.001f, 1.001f })
                for (var component = 0; component < 4; component++)
                {
                    var color = shape.Color; color[component] = invalid;
                    Assert.False(new Primitive(shape.Geometry, shape.Clip, color, shape.Parameters).IsValid);
                }
            foreach (var invalid in new[] { float.NaN, -1, 3 })
            {
                var parameters = shape.Parameters; parameters.X = invalid;
                Assert.False(new Primitive(shape.Geometry, shape.Clip, shape.Color, parameters).IsValid);
            }
            for (var component = 2; component < 4; component++)
            {
                var parameters = shape.Parameters; parameters[component] = 1;
                Assert.False(new Primitive(shape.Geometry, shape.Clip, shape.Color, parameters).IsValid);
            }
        }
        Assert.False(Primitive.Rectangle(0, 0, -1, 1, Vector4.One, Vector4.One).IsValid);
        Assert.False(Primitive.Rectangle(0, 0, 1, -1, Vector4.One, Vector4.One).IsValid);
        Assert.False(Primitive.Line(0, 0, 1, 1, -1, Vector4.One, Vector4.One).IsValid);
        Assert.False(Primitive.Line(0, 0, 1, 1, 8193, Vector4.One, Vector4.One).IsValid);
    }

    [Fact] public void RawFloatColorFuzzMatchesDocumentedUnitInterval() => Gen.Int.Sample(bits =>
    {
        var value = BitConverter.Int32BitsToSingle(bits);
        var legal = value >= 0 && value <= 1;
        Assert.Equal(legal, Primitive.IsValidColor(new(value, .25f, .5f, 1)));
        Assert.Equal(legal, Primitive.IsValidColor(new(0, value, .5f, 1)));
        Assert.Equal(legal, Primitive.IsValidColor(new(0, .25f, value, 1)));
        Assert.Equal(legal, Primitive.IsValidColor(new(0, .25f, .5f, value)));
    }, seed: "5646120400003", iter: 5000);
}
