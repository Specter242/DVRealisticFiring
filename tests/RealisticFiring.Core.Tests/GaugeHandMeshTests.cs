using RealisticFiring.Core;

namespace RealisticFiring.Core.Tests;

/// <summary>
/// The gauges' solid hands (#201): each tapers to its tip with depth and a boss, faces out of the solid
/// everywhere, and stands on its own layer over the face, clear of the next hand and under the stock
/// S282 gauge's glass (its glass 12.2 mm over the printed dial, RF's face 0.6 mm over that).
/// </summary>
public class GaugeHandMeshTests
{
    private const float StockGlassOverFace = 0.0122f - 0.0006f;
    private const float StockHandLength = 0.0588f;

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void EveryFaceLooksOutOfTheSolid(int layer)
    {
        var built = GaugeHandMesh.Build(GaugeHandMesh.ForLayer(layer, StockHandLength));
        Assert.Equal(built.Positions.Length, built.Normals.Length);
        Assert.Equal(0, built.Triangles.Length % 3);
        for (var t = 0; t < built.Triangles.Length; t += 3)
        {
            var (a, b, c) = (built.Triangles[t], built.Triangles[t + 1], built.Triangles[t + 2]);
            var u = Sub(built.Positions, b, a);
            var v = Sub(built.Positions, c, a);
            var cross = (u.Y * v.Z - u.Z * v.Y, u.Z * v.X - u.X * v.Z, u.X * v.Y - u.Y * v.X);
            var n = (built.Normals[3 * a], built.Normals[3 * a + 1], built.Normals[3 * a + 2]);
            Assert.True(cross.Item1 * n.Item1 + cross.Item2 * n.Item2 + cross.Item3 * n.Item3 > 0f, $"triangle {t / 3} faces in");
        }
    }

    [Fact]
    public void ItTapersFromItsRootToItsTipAndHasDepth()
    {
        var shape = GaugeHandMesh.ForLayer(0, StockHandLength);
        var built = GaugeHandMesh.Build(shape);
        var xs = Axis(built, 0);
        var zs = Axis(built, 2);
        Assert.Equal(StockHandLength, xs.Max(), 5);
        Assert.Equal(-shape.Tail, xs.Min(), 5);
        Assert.True(shape.TipWidth < shape.TailWidth && shape.TailWidth < shape.RootWidth);
        Assert.True(shape.RootWidth < 2f * shape.HubRadius, "the boss stands wider than the root");
        Assert.Equal(shape.Bottom, zs.Min(), 6);
        Assert.Equal(shape.Top, zs.Max(), 6);
        Assert.True(shape.Thickness >= 0.001f, "a hand with depth, not a flat plate");
    }

    [Fact]
    public void HandsOnOneDialNeverShareAPlane()
    {
        var below = GaugeHandMesh.ForLayer(0, StockHandLength);
        Assert.True(below.Bottom > 0.0012f, "clear of the printed scale, 1.2 mm over the face");
        for (var layer = 1; layer < 3; layer++)
        {
            var above = GaugeHandMesh.ForLayer(layer, StockHandLength);
            Assert.True(above.Bottom > below.Top, $"hand {layer} clears the dome of the hand under it");
            Assert.True(above.HubRadius < below.HubRadius, $"hand {layer}'s boss is the smaller, so both show");
            below = above;
        }
        Assert.True(below.Top < StockGlassOverFace, "three hands still stand under the glass");
    }

    [Fact]
    public void ItRefusesANonsenseHand()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GaugeHandMesh.ForLayer(-1, StockHandLength));
        Assert.Throws<ArgumentOutOfRangeException>(() => GaugeHandMesh.ForLayer(0, 0f));
    }

    private static (float X, float Y, float Z) Sub(float[] p, int i, int j) =>
        (p[3 * i] - p[3 * j], p[3 * i + 1] - p[3 * j + 1], p[3 * i + 2] - p[3 * j + 2]);

    private static float[] Axis(GaugeHandMesh.Built built, int axis) =>
        Enumerable.Range(0, built.VertexCount).Select(i => built.Positions[3 * i + axis]).ToArray();
}
