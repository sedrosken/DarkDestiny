using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

using ACE.DatLoader;
using ACE.DatLoader.FileTypes;
using ACE.Entity.Enum;
using ACE.Server.Network;

namespace ACE.Server.Command.Handlers
{
    /// Builds a "universal" CustomClothingBase JSON: every part of every listed monster Setup
    /// gets every one of its textures swapped to ONE pattern texture.
    /// Usage: buildpatterncb [cbId] [newTexture]   (defaults 0x10011231 / 0x05003292)
    public static class PatternClothingBaseCommands
    {
        // One Setup per creature family (from aceclassic_world, most-used Setup per CreatureType)
        private static readonly uint[] Setups =
        {
            0x02000AA9, // Mutated Olthoi
            0x02000E08, // Banderling Aggressor
            0x020007DD, // Altered Drudge
            0x02000B4F, // Barker Mosswart
            0x02000A0B, // Agent Dravos
            0x02000040, // Ascendant Tumerok
            0x02001080, // Colossal Mite
            0x02000964, // Albino Tusker
            0x02001121, // Banished Phyntos Wasp
            0x0200003D, // Black Rat
            0x020007CA, // Acidic Coral Golem
            0x02000197, // Apparition
            0x02000037, // Adolescent Ash Gromnie
            0x02000039, // Adult Reedshark
            0x02000004, // Bronze Armoredillo
            0x02000041, // Adirred the Theoretician
            0x0200089A, // Affliction Wisp
            0x020004AA, // K'nath G'erg
            0x02000001, // Abyssal Child
            0x02000486, // Balor
            0x0200047B, // Black Rabbit
            0x02000498, // Afesse Sclavus
            0x02001480, // Gold Shallows Shredder
            0x020002FF, // Banished Monouga
            0x0200049A, // Atakir, the Dark Prince
            0x02000408, // Chalicmere Legion Commander
            0x020005A7, // Blood Shreth
            0x02000E66, // Chaos Chittick
            0x02000992, // Ashen Moarsman
            0x02000F3D, // Olthoi Eviscerator Grub
            0x020004D6, // Brackish Tendril
            0x020003A1, // Full Deru
            0x020006A3, // Controlled Flamma
            0x02000FF8, // Chef Pleist
            0x02001083, // Black Bunny
            0x020006AC, // Astyrrian
            0x020003E3, // Cave-in
            0x020008DA, // Bane Grievver
            0x02000926, // Astis Niffis
            0x02000925, // Dire Ursuin
            0x020008FC, // Caulnalain Crystal
            0x02000938, // Atlatl Minion
            0x02000984, // Nasty Scarecrow
            0x0200099D, // Dread Idol
            0x02000D56, // Gaerlan
            0x0200099E, // Bael'Zharon
            0x02000A04, // Cragstone Tower Controller Doll
            0x02000A03, // Dark Marionette
            0x0200100E, // Cursed Marionette
            0x02000A95, // Carenzi Burrower
            0x02000A43, // Badlands Siraluun
            0x02000A7D, // Aun Akuarea
            0x02000BEE, // Acid
            0x02000BEF, // Brumal
            0x02000CAE, // Conflagration
            0x02001055, // Arbiter
            0x02001227, // Stomach Wall
            0x02000D41, // Martine
            0x02000E1B, // Dark Sarcophagus
            0x020005A2, // Chicken
            0x0200101A, // Biaka
            0x02001036, // Barluuk
            0x02000034, // Oak Target Drudge
            0x02001BA7, // Ensorcelled Weapon
            0x020012A2, // Crazed Fiun
            0x02001251, // Famished Eater
            0x02001252, // Arrogant Penguin
            0x02001240, // Ruschk Draktehn
            0x02001253, // Baby Thrungus
            0x02001255, // Commander Jared Kurth
            0x02001494, // Bloodmouth Remoran
            0x020014BD, // Barbaric Mukkir
            0x0200003A, // Merwart Gurglurg
            0x0200033C, // Sentient Oven
            0x02000C77, // Gelatin
            0x020013F7, // Hot Soup Elemental
            0x020016CA, // Syrup Elemental
            0x020016CF, // Sugar Crystal
            0x020016D2, // Pancake Golem
            0x020016D8, // L'il Pat of Butter
            0x020014C9, // Pumpkin King
            0x020014E0, // Pumpkin Kin
            0x02001749, // Aerbax
            0x0200171C, // Time-Twisted Tusker Guard
        };

        [CommandHandler("buildpatterncb", AccessLevel.Developer, CommandHandlerFlag.None, 0,
            "Builds a universal monster pattern ClothingBase JSON", "[cbId] [newTexture]")]
        public static void HandleBuildPatternCb(Session session, params string[] parameters)
        {
            uint cbId = parameters.Length > 0 ? ParseHex(parameters[0]) : 0x10011231;
            uint newTex = parameters.Length > 1 ? ParseHex(parameters[1]) : 0x05003292;

            var sb = new StringBuilder();
            sb.Append("{\n  \"clothingBaseEffects\": {");
            bool firstSetup = true;
            int setupCount = 0;
            var skipped = new List<string>();

            foreach (var setupId in Setups)
            {
                SetupModel setup;
                try { setup = DatManager.PortalDat.ReadFromDat<SetupModel>(setupId); }
                catch { skipped.Add($"0x{setupId:X8} (read failed)"); continue; }
                if (setup == null || setup.Parts.Count == 0) { skipped.Add($"0x{setupId:X8} (no parts)"); continue; }

                var partSb = new StringBuilder();
                bool firstPart = true;

                for (int i = 0; i < setup.Parts.Count; i++)
                {
                    var gfxId = setup.Parts[i];
                    ACE.DatLoader.FileTypes.GfxObj gfx;
                    try { gfx = DatManager.PortalDat.ReadFromDat<ACE.DatLoader.FileTypes.GfxObj>(gfxId); }
                    catch { continue; }
                    if (gfx == null) continue;

                    var oldTexs = new List<uint>();
                    foreach (var surfId in gfx.Surfaces)
                    {
                        ACE.DatLoader.FileTypes.Surface surf;
                        try { surf = DatManager.PortalDat.ReadFromDat<ACE.DatLoader.FileTypes.Surface>(surfId); }
                        catch { continue; }
                        if (surf == null || surf.OrigTextureId == 0) continue; // solid-color surface, no texture to swap
                        if (!oldTexs.Contains(surf.OrigTextureId)) oldTexs.Add(surf.OrigTextureId);
                    }
                    if (oldTexs.Count == 0) continue;

                    partSb.Append(firstPart ? "\n" : ",\n");
                    firstPart = false;
                    partSb.Append($"        {{\n          \"index\": {i},\n          \"modelId\": \"0x{gfxId:X8}\",\n          \"cloTextureEffects\": [");
                    for (int t = 0; t < oldTexs.Count; t++)
                        partSb.Append($"{(t == 0 ? "" : ",")}\n            {{ \"OldTexture\": \"0x{oldTexs[t]:X8}\", \"NewTexture\": \"0x{newTex:X8}\" }}");
                    partSb.Append("\n          ]\n        }");
                }

                if (firstPart) { skipped.Add($"0x{setupId:X8} (no textured parts)"); continue; }

                sb.Append(firstSetup ? "\n" : ",\n");
                firstSetup = false;
                sb.Append($"    \"0x{setupId:X8}\": {{\n      \"cloObjectEffects\": [");
                sb.Append(partSb);
                sb.Append("\n      ]\n    }");
                setupCount++;
            }

            sb.Append("\n  },\n  \"clothingSubPalEffects\": {\n    \"39\": {\n      \"icon\": 0,\n      \"cloSubPalettes\": []\n    }\n  },\n");
            sb.Append($"  \"id\": \"0x{cbId:X8}\"\n}}\n");

            var path = Path.Combine(AppContext.BaseDirectory, $"{cbId:X8}.json");
            File.WriteAllText(path, sb.ToString());

            CommandHandlerHelper.WriteOutputInfo(session, $"Wrote {setupCount} setups to {path}", ChatMessageType.Broadcast);
            foreach (var s in skipped)
                CommandHandlerHelper.WriteOutputInfo(session, $"Skipped {s}", ChatMessageType.Broadcast);
        }

        private static uint ParseHex(string s)
        {
            s = s.Trim();
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s.Substring(2);
            return Convert.ToUInt32(s, 16);
        }
    }
}
