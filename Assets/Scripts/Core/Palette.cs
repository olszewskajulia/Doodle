using UnityEngine;

namespace Doodle.Core
{
    /// <summary>
    /// Single source of truth for the Cozy Creature Farm Sim art bible palette.
    /// Every material, light, sky, fog, particle, and UI element reads from here.
    /// </summary>
    public static class Palette
    {
        // Environment
        public static readonly Color MeadowGrass = Hex("#72A85B");
        public static readonly Color MeadowLight = Hex("#88BD6B");
        public static readonly Color MeadowBorder = Hex("#4E7D44");
        public static readonly Color PineFoliage = Hex("#3F6B43");
        public static readonly Color SoilDry = Hex("#9E7452");
        public static readonly Color SoilTilled = Hex("#845E40");
        public static readonly Color SoilWet = Hex("#543A29");
        public static readonly Color WoodWarm = Hex("#B67C4D");
        public static readonly Color WoodDark = Hex("#6D482F");
        public static readonly Color StoneWarm = Hex("#C8BCA8");
        public static readonly Color FlowerBlossom = Hex("#F5C76B");
        public static readonly Color FlowerBerry = Hex("#E5786E");

        // Characters
        public static readonly Color PlayerPrimary = Hex("#D87A4A");
        public static readonly Color PlayerSecondary = Hex("#F7EBD5");
        public static readonly Color PlayerSkin = Hex("#F2C7A2");
        public static readonly Color PlayerBoots = Hex("#5B3D2B");

        public static readonly Color CreaturePrimary = Hex("#4BB5D8");
        public static readonly Color CreatureSecondary = Hex("#DDF6FC");
        public static readonly Color CreatureCrest = Hex("#2F85AE");
        public static readonly Color CreatureCheek = Hex("#F49595");

        public static readonly Color SproutPrimary = Hex("#5CB85C");
        public static readonly Color SproutSecondary = Hex("#EEF7D8");
        public static readonly Color SproutLeafDark = Hex("#367A42");

        // Crops
        public static readonly Color SeedColor = Hex("#D8B872");
        public static readonly Color CropSprout = Hex("#8BCF54");
        public static readonly Color CropLeaf = Hex("#559B47");
        public static readonly Color CropRipe = Hex("#F5A631");
        public static readonly Color CropRipeGlow = Hex("#FFD66E");

        // Lighting, shadows & sky
        public static readonly Color SunLight = Hex("#FFE9C6");
        public static readonly Color ShadowTint = Hex("#394A5E");
        public static readonly Color OutlineInk = Hex("#2B333E");
        public static readonly Color SkyZenith = Hex("#68B0E6");
        public static readonly Color SkyHorizon = Hex("#F8E5C2");
        public static readonly Color SkyGround = Hex("#6D6652");
        public static readonly Color AmbientSky = Hex("#9EC6E6");
        public static readonly Color AmbientEquator = Hex("#DDD4BE");
        public static readonly Color AmbientGround = Hex("#6B5A46");
        public static readonly Color FogWarm = Hex("#E8DEC6");

        // UI & feedback
        public static readonly Color UiScrim = Hex("#26303B");
        public static readonly Color UiCard = Hex("#F7EFE0");
        public static readonly Color UiCardBorder = Hex("#C9B79C");
        public static readonly Color UiAccent = Hex("#F2AC38");
        public static readonly Color UiAccentHover = Hex("#FFBE4F");
        public static readonly Color UiWater = Hex("#4BB5D8");
        public static readonly Color UiSuccess = Hex("#66B357");
        public static readonly Color UiTextDark = Hex("#2E2822");
        public static readonly Color UiTextMuted = Hex("#6B5E50");
        public static readonly Color UiTextLight = Hex("#FAF3E6");

        // Water & particles
        public static readonly Color WaterDroplet = Hex("#72D6F5");
        public static readonly Color DustPuff = Hex("#E2D2B4");
        public static readonly Color SunMote = Hex("#FFF1C9");

        public static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        private static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out Color color);
            return color;
        }
    }
}
