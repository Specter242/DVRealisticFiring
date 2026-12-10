using RealisticFiring.Core;

namespace RealisticFiring.Core.Tests;

/// <summary>
/// Inside-out shells of a supplied mesh are turned right side out (#198: the S282 injector steam handle's bar
/// in Lilla's model looked inward everywhere), and shells already right are left alone.
/// </summary>
public class MeshShellsTests
{
    // A closed box, 2 x 1 x 0.5 cm, each face its own four corners (flat shaded, as the model's bar).
    private static (List<float[]> Positions, List<float[]> Normals, int[] Triangles) Box(float x0, bool inward)
    {
        var positions = new List<float[]>();
        var normals = new List<float[]>();
        var triangles = new List<int>();
        var lo = new[] { x0, 0f, 0f };
        var hi = new[] { x0 + 0.02f, 0.01f, 0.005f };
        for (var axis = 0; axis < 3; axis++)
        {
            foreach (var side in new[] { -1, 1 })
            {
                var u = (axis + 1) % 3;
                var v = (axis + 2) % 3;
                var start = positions.Count;
                foreach (var (su, sv) in new[] { (0, 0), (1, 0), (1, 1), (0, 1) })
                {
                    var p = new float[3];
                    p[axis] = side < 0 ? lo[axis] : hi[axis];
                    p[u] = su == 0 ? lo[u] : hi[u];
                    p[v] = sv == 0 ? lo[v] : hi[v];
                    positions.Add(p);
                    var n = new float[3];
                    n[axis] = inward ? -side : side;
                    normals.Add(n);
                }
                // (u, v) corners counterclockwise about +axis: their cross product points along +axis.
                var quad = side > 0 ^ inward ? new[] { 0, 1, 2, 0, 2, 3 } : new[] { 0, 2, 1, 0, 3, 2 };
                foreach (var q in quad)
                    triangles.Add(start + q);
            }
        }
        return (positions, normals, triangles.ToArray());
    }

    private static double Volume(List<float[]> p, int[] t, int from, int to)
    {
        var sum = 0.0;
        for (var i = from; i < to; i += 3)
        {
            var (a, b, c) = (p[t[i]], p[t[i + 1]], p[t[i + 2]]);
            sum += (a[0] * ((double)b[1] * c[2] - (double)b[2] * c[1]) - a[1] * ((double)b[0] * c[2] - (double)b[2] * c[0])
                    + a[2] * ((double)b[0] * c[1] - (double)b[1] * c[0])) / 6.0;
        }
        return sum;
    }

    [Fact]
    public void AnInsideOutBarIsTurnedRightSideOut()
    {
        var (p, n, t) = Box(0f, inward: true);
        Assert.True(Volume(p, t, 0, t.Length) < 0);
        Assert.Equal(12, MeshShells.TurnOutward(p, n, t));
        Assert.Equal(1e-6, Volume(p, t, 0, t.Length), 8);
        // Each face's normal now looks out of the box.
        for (var i = 0; i < p.Count; i++)
        {
            var center = new[] { 0.01f, 0.005f, 0.0025f };
            var dot = 0f;
            for (var k = 0; k < 3; k++)
                dot += n[i][k] * (p[i][k] - center[k]);
            Assert.True(dot > 0f, $"corner {i}'s normal looks in");
        }
    }

    [Fact]
    public void ARightShellBesideItIsLeftAlone()
    {
        var (grip, gripNormals, gripTriangles) = Box(0.05f, inward: false);
        var (bar, barNormals, barTriangles) = Box(0f, inward: true);
        var positions = grip.Concat(bar).ToList();
        var normals = gripNormals.Concat(barNormals).ToList();
        var triangles = gripTriangles.Concat(barTriangles.Select(i => i + grip.Count)).ToArray();
        var before = (int[])triangles.Clone();
        Assert.Equal(12, MeshShells.TurnOutward(positions, normals, triangles));
        Assert.Equal(before.Take(gripTriangles.Length), triangles.Take(gripTriangles.Length));
        Assert.Equal(gripNormals[0], normals[0]);
        Assert.True(Volume(positions, triangles, gripTriangles.Length, triangles.Length) > 0);
    }

    [Fact]
    public void AFlatCardHasNoInsideAndIsLeftAlone()
    {
        var positions = new List<float[]> { new[] { 0f, 0f, 0f }, new[] { 0.1f, 0f, 0f }, new[] { 0f, 0.1f, 0f } };
        var triangles = new[] { 0, 2, 1 };
        Assert.Equal(0, MeshShells.TurnOutward(positions, null, triangles));
        Assert.Equal(new[] { 0, 2, 1 }, triangles);
    }
}
