using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using ACE.Server.Entity.Actions;
using ACE.Server.Network.GameMessages.Messages;

namespace ACE.Server.WorldObjects
{
    /// <summary>
    /// Two boss flags:
    ///   NoPets   (PropertyBool 9035): pets near the boss are sent home and refuse to come out
    ///   PetsOnly (PropertyBool 9036): players can't damage the boss, only pets can
    /// </summary>
    public static class BossPetRules
    {
        // meters from the owner
        public const float NoPetsRange = 40.0f;

        public static bool IsPetsOnly(WorldObject wo) => wo is Creature && !(wo is Player) && !(wo is Pet) && (wo.GetProperty(PropertyBool.PetsOnly) ?? false);

        private static Creature FindNoPetsBoss(Player player)
        {
            if (player?.PhysicsObj?.ObjMaint == null || player.Location == null)
                return null;

            foreach (var creature in player.PhysicsObj.ObjMaint.GetVisibleObjectsValuesOfTypeCreature())
            {
                if (creature == null || creature is Player || creature is Pet || creature.IsDead || creature.IsDestroyed || creature.Location == null)
                    continue;

                if (!(creature.GetProperty(PropertyBool.NoPets) ?? false))
                    continue;

                if (player.Location.DistanceTo(creature.Location) <= NoPetsRange)
                    return creature;
            }
            return null;
        }

        /// <summary>
        /// Called every pet tick, looks for a boss once per second. Returns true if the pet is leaving.
        /// </summary>
        public static bool CheckSendHome(Pet pet, double currentUnixTime)
        {
            if (pet.SentHome)
                return true;

            if (currentUnixTime < pet.NextNoPetsCheck)
                return false;

            pet.NextNoPetsCheck = currentUnixTime + 1.0;

            var owner = pet.P_PetOwner;
            if (owner == null || pet is Companion || pet is ZooAnimal)
                return false;

            var boss = FindNoPetsBoss(owner);
            if (boss == null)
                return false;

            pet.SentHome = true;

            owner.Session?.Network.EnqueueSend(new GameMessageSystemChat($"{boss.Name} is too terrifying! Your pet has fled.", ChatMessageType.Broadcast));

            if (owner.CurrentActivePet == pet)
                owner.CurrentActivePet = null;

            // destroyed one tick later, we are still inside the pet's own tick here
            var chain = new ActionChain();
            chain.AddDelayForOneTick();
            chain.AddAction(pet, () => pet.Destroy());
            chain.EnqueueChain();

            return true;
        }

        public static bool BlockSummon(Player player)
        {
            var boss = FindNoPetsBoss(player);
            if (boss == null)
                return false;

            player.Session?.Network.EnqueueSend(new GameMessageSystemChat($"Your pet refuses to come out while {boss.Name} is nearby.", ChatMessageType.Broadcast));
            return true;
        }
    }
}
