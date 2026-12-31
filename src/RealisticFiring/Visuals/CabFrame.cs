using System.Runtime.CompilerServices;
using RealisticStackEffects;
using UnityEngine;

namespace RealisticFiring.Visuals
{
    /// <summary>
    /// The frame the mod places its own parts in the cab by: the game's
    /// interior holder (<see cref="TrainCar.interior"/>), which the cab's
    /// interior is built under.
    /// <list type="bullet">
    /// <item>The holder is not the car's child. The game copies the car's
    /// pose to it once a frame, in <c>LateUpdate</c>
    /// (<c>TrainCarInteriorPhysics.SyncPosition</c>).</item>
    /// <item>The mod builds its parts when the cab loads, from
    /// <c>Update</c>. By then the car has moved on for this frame while the
    /// holder hasn't.</item>
    /// <item>A part placed by the car's own pose there landed a frame's
    /// travel off the cab and stayed off until the cab next loaded: 12 to
    /// 37 cm at 40 to 60 km/h. The cab reloads whenever the player steps
    /// off the engine onto the tender and back.</item>
    /// <item>AdensWorld (Nexus, 2026-11-14, in VR) saw the S282's injector
    /// come off its spot, and an invisible wall stand in front of the
    /// firehole.</item>
    /// </list>
    /// Placed by the holder's frame, a part is where the car's frame puts it
    /// whenever the two agree (every frame after the sync) and moves with
    /// the cab.
    /// <para>
    /// A cab another mod has moved along its car (Rearranged S282's
    /// arrangements resize the body and move the cab with it, 1.23 m forward
    /// on the 2-8-0; tracker #92) is seated by the moved cab: the frame is
    /// then an empty child of the holder, <see cref="Shift"/> from it. On
    /// every other cab it is the holder itself, as before.
    /// </para>
    /// </summary>
    internal static class CabFrame
    {
        private const string ShiftedName = "[RealisticFiring cab frame]";

        private sealed class Holder
        {
            public Transform Frame;
        }

        private static readonly ConditionalWeakTable<TrainCar, Holder> Holders = new ConditionalWeakTable<TrainCar, Holder>();

        /// <summary>
        /// The frame for <paramref name="car"/>'s cab parts, in the car's own
        /// coordinates: the interior holder (shifted with a moved cab), or the
        /// car itself where it has none.
        /// </summary>
        internal static Transform Of(TrainCar car)
        {
            if (car == null)
                return null;
            if (car.interior == null)
                return car.transform;
            var shift = Shift(car);
            if (shift == Vector3.zero)
                return car.interior;
            var holder = Holders.GetValue(car, _ => new Holder());
            if (holder.Frame == null || holder.Frame.parent != car.interior)
            {
                holder.Frame = new GameObject(ShiftedName).transform;
                holder.Frame.SetParent(car.interior, false);
            }
            holder.Frame.localPosition = shift;
            holder.Frame.localRotation = Quaternion.identity;
            return holder.Frame;
        }

        /// <summary>
        /// How far another mod has moved <paramref name="car"/>'s cab from
        /// where the game put it, in the car's frame (zero where none has):
        /// its loaded interior against its prefab's place, or with the cab
        /// unloaded its teleport point against the car prefab's.
        /// </summary>
        internal static Vector3 Shift(TrainCar car) => CabPosition.Shift(car);
    }
}
