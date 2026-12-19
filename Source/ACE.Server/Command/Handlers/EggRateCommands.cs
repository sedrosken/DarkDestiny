using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using ACE.Server.Managers;
using ACE.Server.Network;
using ACE.Server.WorldObjects;

namespace ACE.Server.Command.Handlers
{
    public static class EggRateCommands
    {
        /// <summary>
        /// Custom PropertyFloat 9002, on a player: personal pet egg drop rate, 1 in N kills.
        /// </summary>
        private const PropertyFloat EggDropOneIn = (PropertyFloat)9002;

        /// <summary>
        /// Called from Creature_Death.cs: the character's own rate if one is set, otherwise the normal rate.
        /// </summary>
        public static double GetDropChance(Player player, double normalChance)
        {
            var oneIn = player.GetProperty(EggDropOneIn);
            return oneIn.HasValue ? 1.0 / oneIn.Value : normalChance;
        }

        /// <summary>
        /// Admin command: give one character their own pet egg drop rate. Saved on the character.
        ///   @eggrate Some Name 500  -- 1 in 500 kills
        ///   @eggrate Some Name off  -- back to the normal server rate
        ///   @eggrate Some Name      -- show their current setting
        /// </summary>
        [CommandHandler("eggrate", AccessLevel.Admin, CommandHandlerFlag.None, 1,
            "Sets a pet egg drop rate for one character.",
            "<character name> <number | off>\nExample: @eggrate Some Name 500  (1 in 500 kills)")]
        public static void HandleEggRate(Session session, params string[] parameters)
        {
            // character names never contain digits, so a numeric (or "off") last word is the setting
            var last = parameters[parameters.Length - 1].Replace(",", "").ToLowerInvariant();
            var isOff = last == "off";
            var isNumber = int.TryParse(last, out var oneIn);
            var hasSetting = parameters.Length > 1 && (isOff || isNumber);

            var name = string.Join(" ", parameters, 0, hasSetting ? parameters.Length - 1 : parameters.Length);

            var player = PlayerManager.FindByName(name);
            if (player == null)
            {
                CommandHandlerHelper.WriteOutputInfo(session, $"No character named \"{name}\" was found.");
                return;
            }

            if (hasSetting)
            {
                if (isOff)
                    player.RemoveProperty(EggDropOneIn);
                else if (oneIn < 1)
                {
                    CommandHandlerHelper.WriteOutputInfo(session, "The number must be 1 or higher (500 = 1 in 500 kills).");
                    return;
                }
                else
                    player.SetProperty(EggDropOneIn, oneIn);

                player.SaveBiotaToDatabase();
            }

            var current = player.GetProperty(EggDropOneIn);

            CommandHandlerHelper.WriteOutputInfo(session, current.HasValue
                ? $"{player.Name}'s egg drop rate: 1 in {current.Value:N0} kills."
                : $"{player.Name} uses the normal egg drop rate.");
        }
    }
}
