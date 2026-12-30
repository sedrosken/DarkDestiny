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
        private const string Usage = "iplimit list | iplimit <ip> <count> | iplimit <ip> remove | iplimit landblock list | iplimit landblock <add|remove> <landblock|here>";

        [CommandHandler("iplimit", AccessLevel.Admin, CommandHandlerFlag.None, 1, "Manages per-IP account limit overrides and exempt landblocks", Usage)]
        public static void HandleIpLimit(Session session, params string[] parameters)
        {
            if (parameters[0].ToLower() == "landblock")
            {
                HandleLandblock(session, parameters);
                return;
            }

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

        private static void HandleLandblock(Session session, string[] parameters)
        {
            var action = parameters.Length > 1 ? parameters[1].ToLower() : "";
            var exempt = IpAccountLimiter.GetExemptLandblocks();

            if (action == "list" && parameters.Length == 2)
            {
                var list = string.Join("", exempt.Select(l => $", {l:X4}"));
                CommandHandlerHelper.WriteOutputInfo(session, $"Landblocks exempt from the IP account limit: {IpAccountLimiter.PenLandblock:X4} (Abandoned Mine, always exempt){list}");
                return;
            }

            if ((action != "add" && action != "remove") || parameters.Length != 3)
            {
                CommandHandlerHelper.WriteOutputInfo(session, Usage);
                return;
            }

            uint landblock;

            if (parameters[2].ToLower() == "here")
            {
                if (session?.Player == null)
                {
                    CommandHandlerHelper.WriteOutputInfo(session, "\"here\" only works in-game. Use a landblock ID such as 01FB.");
                    return;
                }
                landblock = session.Player.Location.Cell >> 16;
            }
            else if (!IpAccountLimiter.TryParseLandblock(parameters[2], out landblock))
            {
                CommandHandlerHelper.WriteOutputInfo(session, $"{parameters[2]} is not a landblock ID. Use 4 hex digits such as 01FB, or a full cell such as 0x01FB0206.");
                return;
            }

            if (landblock == IpAccountLimiter.PenLandblock)
            {
                CommandHandlerHelper.WriteOutputInfo(session, $"{landblock:X4} is the Abandoned Mine, which is always exempt.");
                return;
            }

            if (action == "add" ? !exempt.Add(landblock) : !exempt.Remove(landblock))
            {
                CommandHandlerHelper.WriteOutputInfo(session, $"Landblock {landblock:X4} is {(action == "add" ? "already" : "not")} exempt.");
                return;
            }

            PropertyManager.ModifyString("ip_account_limit_exempt_landblocks", string.Join(",", exempt.Select(l => l.ToString("X4"))));

            // clear any boot timers the new exemption now allows
            if (action == "add")
                IpAccountLimiter.RecheckAllPending();

            var result = action == "add"
                ? $"Landblock {landblock:X4} is now exempt from the IP account limit."
                : $"Landblock {landblock:X4} is no longer exempt from the IP account limit.";

            CommandHandlerHelper.WriteOutputInfo(session, result);
            PlayerManager.BroadcastToAuditChannel(session?.Player, result);
        }
    }
}
