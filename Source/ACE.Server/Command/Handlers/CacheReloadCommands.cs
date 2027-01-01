using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using log4net;

using ACE.Common;
using ACE.Database;
using ACE.DatLoader;
using ACE.Entity.Enum;
using ACE.Server.Entity;
using ACE.Server.Entity.Actions;
using ACE.Server.Factories;
using ACE.Server.Managers;
using ACE.Server.Network;
using ACE.Server.Physics.Animation;
using ACE.Server.Physics.Entity;
using ACE.Server.Physics.Util;
using ACE.Server.WorldObjects;

namespace ACE.Server.Command.Handlers
{
    // Things that used to need a server restart. See claude/RESTART_OR_CLEARCACHE_GUIDE.md
    public static class CacheReload
    {
        private static readonly ILog log = LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        private static void Tell(Session session, string message) => CommandHandlerHelper.WriteOutputInfo(session, message);

        private static void OnWorldThread(Action action) => WorldManager.ActionQueue.EnqueueAction(new ActionEventDelegate(action));

        // one failed step must not stop the others
        private static void Try(Session session, string what, Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                log.Error($"Reloading {what} failed: {ex}");
                Tell(session, $"Reloading {what} FAILED: {ex.Message}");
            }
        }

        // ---------------- used by @clearcache ----------------

        public static void ReloadEvents(Session session)
        {
            OnWorldThread(() => Try(session, "events", () => Tell(session, $"Reloading events: {EventManager.Reload()}")));
        }

        public static void ReloadOther(Session session)
        {
            Tell(session, "Clearing everything else (house portals, telepoi spots, loot materials, body parts, clothing jsons, starter gear, server properties)");

            Try(session, "house portals, telepoi spots and loot materials", DatabaseManager.World.ClearMiscCaches);
            Try(session, "houses", () =>
            {
                HouseManager.BuildHouseIdToGuid();
                if (HouseList.AllHouses != null)
                    HouseList.AllHouses = DatabaseManager.World.GetHousesAll();
            });
            Try(session, "body parts", Creature.ClearBodyPartTables);
            Try(session, "pet sizes", () => Pet.PetRadiusCache = new Dictionary<uint, float>());
            Try(session, "hooks", Hook.ClearHookReferences);
            Try(session, "treasure maps", TreasureMap.ReloadTreasureMaps);
            Try(session, "clothing", ClearClothing);
            Try(session, "server properties", PropertyManager.ResyncVariables);
            Try(session, "starter gear", () =>
            {
                if (!StarterGearFactory.Reload())
                    Tell(session, "The starter gear json could not be read, still using the old one. The server log says why.");
            });
        }

        // ClothingBases, from the dat or from the CustomClothingBase jsons
        private static void ClearClothing()
        {
            var cache = DatManager.PortalDat.FileCache;
            foreach (var id in cache.Keys.Where(k => k > 0x10000000 && k <= 0x10FFFFFF).ToList())
                cache.TryRemove(id, out _);
        }

        // ---------------- @reload-all-landblocks ----------------

        [CommandHandler("reload-all-landblocks", AccessLevel.Admin, CommandHandlerFlag.None, 0, "Clears the caches, then reloads every loaded landblock. Monsters, corpses and summoned pets everywhere are reset.")]
        public static void HandleReloadAllLandblocks(Session session, params string[] parameters)
        {
            Processors.DeveloperContentCommands.HandleClearCache(session);

            OnWorldThread(() =>
            {
                var unloaded = UnloadIdleLandblocks();
                var delay = 0.0;
                var count = 0;

                foreach (var landblock in LandblockManager.GetLoadedLandblocks())
                {
                    if (IsIdle(landblock) || !landblock.CreateWorldObjectsCompleted)
                        continue;

                    // spread out, so the server does not stall
                    delay += 0.1;
                    count++;

                    var chain = new ActionChain();
                    chain.AddDelaySeconds(delay);
                    chain.AddAction(WorldManager.ActionQueue, () =>
                    {
                        // it may have unloaded by itself in the meantime
                        if (LandblockManager.GetLoadedLandblocks().Contains(landblock))
                            DeveloperCommands.ReloadLandblock(landblock);
                    });
                    chain.EnqueueChain();
                }

                Tell(session, $"Reloading {count} landblocks over the next {Math.Ceiling(delay)} seconds. {unloaded} empty ones were unloaded and load fresh when someone goes there.");
            });
        }

        private static bool IsIdle(Landblock landblock) => landblock.IsDormant && !landblock.Permaload && landblock.HasNoKeepAliveObjects;

        // same thing the server does by itself after 30 minutes without players
        private static int UnloadIdleLandblocks()
        {
            var idle = LandblockManager.GetLoadedLandblocks().Where(IsIdle).ToList();
            foreach (var landblock in idle)
                LandblockManager.AddToDestructionQueue(landblock);
            return idle.Count;
        }

        // ---------------- @reload-character ----------------

        [CommandHandler("reload-character", AccessLevel.Admin, CommandHandlerFlag.None, 1, "Reads a logged out character from the shard database again, after editing it there.", "<name>")]
        public static void HandleReloadCharacter(Session session, params string[] parameters)
        {
            PlayerManager.ReloadOfflinePlayer(string.Join(" ", parameters), out var message);
            Tell(session, message);
        }
    }
}
