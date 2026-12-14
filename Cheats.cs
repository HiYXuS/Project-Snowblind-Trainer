using System;
using System.Linq;

namespace SnowblindTrainer
{
    /// <summary>A spot in Snowblind.SP's code that a cheat redirects into a code cave.</summary>
    internal sealed class Patch
    {
        public Patch(uint rva, string original)
        {
            Rva = rva;
            Original = Cheats.Hex(original);
        }

        /// <summary>Offset from the module base (0x400000 for the Steam build).</summary>
        public uint Rva { get; }

        /// <summary>The game's own instructions at that spot, restored when the cheat turns off.</summary>
        public byte[] Original { get; }
    }

    internal sealed class Cheat
    {
        public Cheat(string name, string description, Patch patch, string cave)
        {
            Name = name;
            Description = description;
            Patch = patch;
            Cave = Cheats.Hex(cave);
        }

        public string Name { get; }
        public string Description { get; }
        public Patch Patch { get; }

        /// <summary>Replacement code. It ends in "E9 00 00 00 00"; the jump back is filled in at runtime.</summary>
        public byte[] Cave { get; }
    }

    /// <summary>
    /// Cheat tables from SeryogaSK's original +11 trainer (v1.1.0.2), for Project: Snowblind 1.0.0.1 (Steam).
    /// Each original byte sequence was checked against the installed Snowblind.SP.
    /// </summary>
    internal static class Cheats
    {
        public static readonly Cheat[] Toggles =
        {
            new Cheat("Unlimited Health", "Health stays locked at 999",
                new Patch(0x0DEECC, "D9 86 CC 03 00 00"),
                "C7 86 CC 03 00 00 00 C0 79 44 D9 86 CC 03 00 00 E9 00 00 00 00"),

            new Cheat("Unlimited Energy", "Augmentation energy never drains",
                new Patch(0x13C503, "D8 8F B0 06 00 00"),
                "C7 87 B0 06 00 00 00 C0 79 44 D8 8F B0 06 00 00 E9 00 00 00 00"),

            new Cheat("No Cooldown", "Augmentations recharge instantly",
                new Patch(0x12DE4F, "8B 8B C8 06 00 00"),
                "C7 83 C8 06 00 00 00 00 80 3F 8B 8B C8 06 00 00 E9 00 00 00 00"),

            new Cheat("No Reload", "Keep firing without reloading",
                new Patch(0x14457D, "DB 41 40 DB 41 10"),
                "52 8B 51 10 89 51 40 5A DB 41 10 E9 00 00 00 00"),

            new Cheat("Unlimited Ammo", "Ammo count stays full",
                new Patch(0x13FCDB, "8B 40 08 3D E8 03 00 00"),
                "53 8B 58 04 89 58 08 5B 8B 40 08 3D E8 03 00 00 E9 00 00 00 00"),

            new Cheat("Unlimited Items", "Grenades and items never run out",
                new Patch(0x1406D5, "8B 40 08 3D E8 03 00 00"),
                "55 8B 68 04 89 68 08 5D 8B 40 08 3D E8 03 00 00 E9 00 00 00 00"),

            new Cheat("Unlimited Vehicle Health", "Vehicle health stays locked at 2000",
                new Patch(0x1609D8, "D9 46 60 8B 46 60"),
                "C7 46 60 00 00 FA 44 D9 46 60 8B 46 60 E9 00 00 00 00"),

            // The original build had a second jump here hard-coded to the author's own memory
            // layout (E9 3F C3 6A DB), which could crash on other PCs. It now jumps 0 bytes, i.e.
            // falls through to the real jump back, which is what it was meant to do.
            new Cheat("One-Hit Kills", "Enemies go down in a single hit",
                new Patch(0x01C36D, "D9 86 E4 00 00 00"),
                "83 7E 30 01 0F 84 15 00 00 00 C7 86 E4 00 00 00 00 00 00 00 D9 86 E4 00 00 00 " +
                "E9 15 00 00 00 C7 86 E4 00 00 00 00 00 DC 42 D9 86 E4 00 00 00 E9 00 00 00 00 " +
                "E9 00 00 00 00"),

            new Cheat("Vehicle Weapon: No Overheat", "Minigun only",
                new Patch(0x166121, "D8 45 44 D9 55 44"),
                "C7 45 44 00 00 00 00 D9 55 44 E9 00 00 00 00"),

            new Cheat("Rapid Fire", "Reload a save to reset after turning off",
                new Patch(0x0EE93E, "D8 59 14 DF E0"),
                "C7 41 14 00 00 00 00 DF E0 E9 00 00 00 00"),
        };

        public static readonly Patch ObjectColor = new Patch(0x2AAD2F, "D9 40 04 D8 0D 64 0E FE 00");

        public static readonly byte[] GreenCave =
            Hex("C7 40 04 00 00 10 41 D9 40 04 D8 0D 64 0E FE 00 E9 00 00 00 00");

        public static readonly byte[] PurpleCave =
            Hex("C7 40 04 00 00 00 00 D9 40 04 D8 0D 64 0E FE 00 E9 00 00 00 00");

        public static byte[] Hex(string text) =>
            text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(b => Convert.ToByte(b, 16))
                .ToArray();
    }
}
