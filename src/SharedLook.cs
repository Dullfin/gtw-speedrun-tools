namespace SpeedrunTools
{
    /// <summary>
    /// The active profile's look, for other mods to match (Practice Mod reads this by reflection, so neither
    /// mod needs the other). Look is "game" or "tools"; Primary and Secondary are "#RRGGBB".
    /// </summary>
    public static class SharedLook
    {
        public static string Look => Store.Active?.Look ?? "game";
        public static string Primary => Store.Active?.Primary ?? Theme.GamePrimary;
        public static string Secondary => Store.Active?.Secondary ?? Theme.GameSecondary;
    }
}
