using Xunit;
namespace RealisticFiring.Core.Tests;

public class FireholeViewTests
{
    // The game's desktop camera clips at 0.1 m.
    private const float Near = 0.1f;

    [Fact] public void AHeadAtTheDoorDropsTheLimit()
    {
        // Job 4251's cut cases: the eye 0.1 m and 0 m from the Hudson's hole plane, over the hole and beside it.
        Assert.True(FireholeView.AtDoor(0.5f, 0.5f, -0.10f, Near));
        Assert.True(FireholeView.AtDoor(-0.13f, -0.14f, -0.10f, Near));   // x -0.4, y -0.05 on the 0.63 x 0.365 m hole
        Assert.True(FireholeView.AtDoor(1.45f, 0.41f, 0f, Near));         // x +0.6, y +0.15, in the plane
        // In the door's mouth, past the plane.
        Assert.True(FireholeView.AtDoor(0.5f, 0.5f, 0.2f, Near));
    }

    [Fact] public void FromTheCabTheLimitStays()
    {
        // 0.2 m out and beyond, where no view showed a cut.
        Assert.False(FireholeView.AtDoor(0.5f, 0.5f, -0.25f, Near));
        Assert.False(FireholeView.AtDoor(0.5f, 1.5f, -0.6f, Near));
        // The fireman's usual stand, a metre back and above the door.
        Assert.False(FireholeView.AtDoor(0.5f, 2.5f, -1.0f, Near));
    }

    [Fact] public void TheReachFollowsTheNearPlane()
    {
        // 0.2 m out: inside the reach at the desktop's 0.1 m, outside it at 2 cm.
        Assert.True(FireholeView.AtDoor(0.5f, 0.5f, -0.2f, Near));
        Assert.False(FireholeView.AtDoor(0.5f, 0.5f, -0.2f, 0.02f));
        // A camera that clips nothing still has the door's own face to reach.
        Assert.True(FireholeView.AtDoor(0.5f, 0.5f, -0.1f, 0f));
        Assert.False(FireholeView.AtDoor(0.5f, 0.5f, -0.13f, -1f));
    }

    [Fact] public void AwayFromTheDoorTheLimitStays()
    {
        // Close to the plane, but under the cab or out beside it: the exterior views the limit is for.
        Assert.False(FireholeView.AtDoor(0.5f, -1.5f, -0.05f, Near));
        Assert.False(FireholeView.AtDoor(-2.5f, 0.5f, -0.05f, Near));
        Assert.False(FireholeView.AtDoor(3.5f, 0.5f, 0f, Near));
        // Deep in the box beyond the mouth: the shader's own inside rule applies.
        Assert.False(FireholeView.AtDoor(0.5f, 0.5f, 0.8f, Near));
    }

    [Fact] public void NotANumberKeepsTheLimit()
    {
        Assert.False(FireholeView.AtDoor(float.NaN, 0.5f, 0f, Near));
        Assert.False(FireholeView.AtDoor(0.5f, 0.5f, float.NaN, Near));
        Assert.False(FireholeView.AtDoor(0.5f, 0.5f, 0f, float.NaN));
    }
}
