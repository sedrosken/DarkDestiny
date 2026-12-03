using System.Linq;
using System.Net;

using ACE.Entity.Enum;
using ACE.Server.Managers;
using ACE.Server.Network;
using ACE.Server.Network.Managers;

namespace ACE.Server.Command.Handlers
{
    public static class IpLimitCommands
    {
        private const string Usage = "iplimit list | iplimit <ip> <count> | iplimit <ip> remove";

        [CommandHandler("iplimit", AccessLevel.Admin, CommandHandlerFlag.None, 1, "Manages per-IP account limit overrides", Usage)]
        public static void HandleIpLimit(Session session, params string[] parameters)
        {
            var overrides = IpAccountLimiter.GetOverrides();

            if (parameters[0].ToLower() == "list")
            {
                var list = overrides.Count == 0 ? "none" : string.Join(", ", overrides.Select(o => $"{o.Key} = {o.Value}"));
                CommandHandlerHelper.WriteOutputInfo(session, $"Default limit: {PropertyManager.GetLong("ip_account_limit").Item}. Overrides: {list}");
                return;
            }

            if (parameters.Length != 2 || !IPAddress.TryParse(parameters[0], out var address))
            {
                CommandHandlerHelper.WriteOutputInfo(session, Usage);
                return;
            }

            var ip = address.ToString();
            string result;

            if (parameters[1].ToLower() == "remove")
            {
                if (!overrides.Remove(ip))
                {
                    CommandHandlerHelper.WriteOutputInfo(session, $"{ip} has no override.");
                    return;
                }
                result = $"Removed the account limit override for {ip}.";
            }
            else if (long.TryParse(parameters[1], out var count) && count > 0)
            {
                overrides[ip] = count;
                result = $"Account limit for {ip} set to {count}.";
            }
            else
            {
                CommandHandlerHelper.WriteOutputInfo(session, Usage);
                return;
            }

            PropertyManager.ModifyString("ip_account_limit_overrides", string.Join(",", overrides.Select(o => $"{o.Key}={o.Value}")));

            // clear any boot timers the new limit now allows
            IpAccountLimiter.RecheckPending(address);

            CommandHandlerHelper.WriteOutputInfo(session, result);
            PlayerManager.BroadcastToAuditChannel(session?.Player, result);
        }
    }
}
