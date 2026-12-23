using System.Collections.Generic;
using System.Linq;

using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using ACE.Entity.Models;
using ACE.Server.Entity.Actions;
using ACE.Server.Network.GameMessages.Messages;

namespace ACE.Server.WorldObjects
{
    /// <summary>
    /// Luminary Guard look kit glow (see claude/MONSTER_LOOK_GUIDE.md).
    /// v4 (2026-12-07):
    ///  - The client does NOT apply an effect-table change sent with PrivateUpdateDataID (found: equipping after a login with the stock table never glowed).
    ///    So every human player simply ALWAYS uses effect table 0x3400FF00 (exact superset of stock 0x34000004 + the glow entry), set at login
    ///    before the player's own CreateObject. No table switching at runtime anymore.
    ///  - The glow is PLAYED (GameMessageScript SpecialState9 -> 0x33000F60): on equip (everyone + self), when another player starts
    ///    seeing the wearer (TrackObject, like SneakingBegin), and to self 3 s after login.
    ///  - Glow can't be switched off on a client once started (unnamed emitters); user wants it that way.
    /// </summary>
    partial class Player
    {
        public const uint LuminaryClothingBase = 0x10011300;

        /// <summary>
        /// v5 (2026-12-07): every monster-look kit ClothingBase -> the PlayScript key of its glow in our table 0x3400FF00
        /// (dat: LuminaryGlowTable + KnightGlowTable tools). To add a kit: add a line here + its key in the dat table.
        /// </summary>
        private static readonly Dictionary<uint, PlayScript> LookKitGlows = new()
        {
            { 0x10011300, (PlayScript)0x80 },   // Luminary Guard      -> SpecialState9 -> 0x33000F60
            { 0x10011292, (PlayScript)0x78 },   // Galvanic Knight     -> SpecialState1 -> 0x33000F63
            { 0x10011293, (PlayScript)0x79 },   // Ancient Aqueous Knight   -> SpecialState2 -> 0x33000F61
            { 0x10011294, (PlayScript)0x7A },   // Ancient Tenebrous Knight -> SpecialState3 -> 0x33000F5F
            { 0x10011295, (PlayScript)0x7B },   // Ancient Incendiary Guardian -> SpecialState4 -> 0x33000F5E
            { 0x10011296, (PlayScript)0x7C },   // Glacial Knight      -> SpecialState5 -> 0x33000F62
            { 0x10011297, (PlayScript)0x7D },   // Caustic Knight      -> SpecialState6 -> 0x33000F5D
        };

        private static bool IsLookKit(WorldObject i) => i?.ClothingBase != null && LookKitGlows.ContainsKey(i.ClothingBase.Value);

        /// <summary>
        /// v6 (2026-12-23): the glow of one item. A glow kit (Tailoring.GlowApply) stores its key on the armor as PropertyInt.LookGlow (10048)
        /// and wins over the glow that comes with a look kit's ClothingBase. Null = no glow.
        /// </summary>
        private static PlayScript? GlowOf(WorldObject i)
        {
            if (i == null) return null;

            var glow = i.GetProperty(PropertyInt.LookGlow);
            if (glow != null) return (PlayScript)glow.Value;

            return IsLookKit(i) ? LookKitGlows[i.ClothingBase.Value] : null;
        }

        /// <summary>Every different glow on this player's equipped items.</summary>
        private List<PlayScript> WornKitGlows() =>
            EquippedObjects.Values.Select(GlowOf).Where(g => g != null).Select(g => g.Value).Distinct().ToList();

        private const uint LuminaryFxTable      = 0x3400FF00;

        private const uint HumanMaleSetup   = 0x02000001;
        private const uint HumanFemaleSetup = 0x0200004E;

        private bool IsHumanSetup => SetupTableId == HumanMaleSetup || SetupTableId == HumanFemaleSetup;

        public bool IsWearingLuminary => IsHumanSetup && EquippedObjects.Values.Any(IsLookKit);

        /// <summary>
        /// Called from Creature_Networking.CalculateObjDesc: puts every Luminary-look item LAST in the draw order,
        /// so its parts win over a helm/other armor drawn on the same body part.
        /// </summary>
        public static List<WorldObject> LuminaryDrawLast(Creature creature, List<WorldObject> eo)
        {
            if (creature is not Player p || !p.IsWearingLuminary)
                return eo;

            return eo.Where(i => !IsLookKit(i)).Concat(eo.Where(IsLookKit)).ToList();
        }

        /// <summary>
        /// Called from Creature_Networking.CalculateObjDesc right after the item loop (v2 of the helm fix, 2026-12-07):
        /// draw order alone did not stop a helm showing. For body parts 0-16 (all covered by the Luminary look) keep ONLY the
        /// last AnimPartChange per part (= the Luminary one, because LuminaryDrawLast put those items last) and drop earlier ones.
        /// v3 (2026-12-07): also drop parts 21 (helmet slot) and 22 (hair slot) — the user's custom helms use those, and the
        /// Luminary look doesn't set them, so they slipped through.
        /// </summary>
        public static void LuminaryKeepLastParts(Creature creature, ACE.Entity.ObjDesc objDesc)
        {
            if (creature is not Player p || !p.IsWearingLuminary)
                return;

            var seen = new HashSet<byte>();
            var keep = new List<PropertiesAnimPart>();
            for (var i = objDesc.AnimPartChanges.Count - 1; i >= 0; i--)
            {
                var a = objDesc.AnimPartChanges[i];
                if (a.Index == 21 || a.Index == 22)
                    continue;   // custom helm / hair slot models — hidden under the Luminary head
                if (a.Index <= 16 && !seen.Add(a.Index))
                    continue;   // an earlier (non-Luminary) model for a part the Luminary look already sets
                keep.Add(a);
            }
            keep.Reverse();
            objDesc.AnimPartChanges = keep;
        }

        /// <summary>Called from Creature_Equipment after an item is equipped / removed.</summary>
        public void UpdateLuminaryGlow(WorldObject changedItem)
        {
            var glow = GlowOf(changedItem);
            if (glow == null || !IsHumanSetup)
                return;

            var count = EquippedObjects.Values.Count(i => GlowOf(i) == glow);
            var equipped = changedItem.CurrentWieldedLocation != null;

            if (equipped && count == 1)
            {
                // first piece with THIS glow put on -> start the glow for everyone nearby + self
                EnqueueBroadcast(true, new GameMessageScript(Guid, glow.Value));
            }
            // last piece taken off: nothing is sent — everyone who already sees the glow keeps it until they reload this player
            // (relog / leave range). User decision 2026-12-07 (wearer wanted others to keep seeing it too).
        }

        /// <summary>Called from SendSelf BEFORE the player's own CreateObject.</summary>
        public void LuminaryGlowOnLogin()
        {
            if (!IsHumanSetup) return;

            if (PhysicsTableId != LuminaryFxTable)
                PhysicsTableId = LuminaryFxTable;     // permanent superset of the stock human table
            DefaultScriptId = null;                   // clear the v1/v2 property if a character still has it

            if (WornKitGlows().Count == 0) return;

            var chain = new ActionChain();
            chain.AddDelaySeconds(3);
            chain.AddAction(this, () => { foreach (var g in WornKitGlows()) Session?.Network.EnqueueSend(new GameMessageScript(Guid, g)); });
            chain.EnqueueChain();
        }

        /// <summary>Called from TrackObject: viewer just received the CreateObject of 'seen'.</summary>
        public static void LuminaryGlowOnTrack(Player viewer, WorldObject seen)
        {
            if (seen is Player p && p.IsHumanSetup)
                foreach (var g in p.WornKitGlows())
                    viewer.Session.Network.EnqueueSend(new GameMessageScript(p.Guid, g));
        }
    }
}
