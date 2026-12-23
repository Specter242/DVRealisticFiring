namespace RealisticFiring
{
 public static class CommsTabletSettings
    {
        /// <summary>The buttons, in order: the same as Unity Mod Manager's General page, Equipment and Recovery.</summary>
        public static string[] Actions() => EquipmentActions.Labels;

        /// <summary>A line under each of <see cref="Actions"/>.</summary>
        public static string[] ActionHelp() => EquipmentActions.Help;

        /// <summary>
        /// Does action <paramref name="index"/> at once, as its own button does
        /// (the multiplayer guest path included), an item given in front of the
        /// player and never in their hand, which usually holds the tablet; shows
        /// its notice under the crosshair and returns it for the tablet's status
        /// strip; null for no such action.
        /// </summary>
        public static string Act(int index)
        {
            var notice = EquipmentActions.Run(index);
            if (!string.IsNullOrEmpty(notice))
                FireController.Announce(notice);
            return notice;
        }
    }
}
