using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;

using ACE.Entity.Enum;
using ACE.Server.Entity.Actions;
using ACE.Server.Managers;

using Position = ACE.Entity.Position;

namespace ACE.Server.Network.Managers
{
    /// <summary>
    /// Limits how many accounts from one IP may be OUTSIDE the Abandoned Mine landblock at the same time.
    /// Accounts inside the mine never count against the limit and are never booted.
    /// Landblocks listed in ip_account_limit_exempt_landblocks are treated the same way as the mine.
    /// </summary>
    public static class IpAccountLimiter
    {
        // Abandoned Mine ("sub") landblock. portalabandonedmine lands at 0x01C9022D, /sub lands at 0x01C90234.
        public const uint PenLandblock = 0x01C9;

        // same spot the /sub command uses
        public static readonly Position MinePen = new Position(0x01C90234, 75.240158f, -30.138903f, 0.005f, 0f, 0f, -0.998830f, -0.048363f);

        /// <summary>
        /// Serializes "decide whether a player is over the limit, then mark them" so two players can't both claim the last slot.
        /// </summary>
        public static readonly object Gate = new object();

        /// <summary>
        /// True if the limit does not apply at this cell: the Abandoned Mine, or a landblock in ip_account_limit_exempt_landblocks.
        /// </summary>
        public static bool IsPenLandblock(uint cell)
        {
            var landblock = cell >> 16;

            return landblock == PenLandblock || GetExemptLandblocks().Contains(landblock);
        }

        /// <summary>
        /// Parses ip_account_limit_exempt_landblocks ("01FB,7D60"). Malformed entries are ignored.
        /// The Abandoned Mine is always exempt and is not included here.
        /// </summary>
        public static SortedSet<uint> GetExemptLandblocks()
        {
            var landblocks = new SortedSet<uint>();

            var entries = PropertyManager.GetString("ip_account_limit_exempt_landblocks").Item
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            foreach (var entry in entries)
            {
                if (TryParseLandblock(entry, out var landblock))
                    landblocks.Add(landblock);
            }

            return landblocks;
        }

        /// <summary>
        /// Accepts a 4 digit hex landblock (01FB) or an 8 digit hex cell as shown by /loc (01FB0206), with or without 0x.
        /// </summary>
        public static bool TryParseLandblock(string input, out uint landblock)
        {
            landblock = 0;

            var hex = input.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? input.Substring(2) : input;

            if (hex.Length != 4 && hex.Length != 8)
                return false;

            if (!uint.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var id))
                return false;

            landblock = hex.Length == 8 ? id >> 16 : id;
            return true;
        }

        public static bool IsExempt(Session session)
        {
            if (!PropertyManager.GetBool("ip_account_limit_enabled").Item)
                return true;

            if (session.AccessLevel > AccessLevel.Player) // never restrict staff
                return true;

            var whitelist = PropertyManager.GetString("ip_account_limit_whitelist").Item
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            return whitelist.Contains(session.EndPointC2S.Address.ToString());
        }

        /// <summary>
        /// Parses ip_account_limit_overrides ("ip=count,ip=count"). Malformed entries are ignored.
        /// </summary>
        public static Dictionary<string, long> GetOverrides()
        {
            var overrides = new Dictionary<string, long>();

            var entries = PropertyManager.GetString("ip_account_limit_overrides").Item
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            foreach (var entry in entries)
            {
                var parts = entry.Split('=', StringSplitOptions.TrimEntries);

                if (parts.Length == 2 && long.TryParse(parts[1], out var count) && count > 0)
                    overrides[parts[0]] = count;
            }

            return overrides;
        }

        /// <summary>
        /// The override for this IP if one is set, otherwise ip_account_limit.
        /// </summary>
        public static long GetLimit(IPAddress address)
        {
            if (GetOverrides().TryGetValue(address.ToString(), out var count))
                return count;

            return PropertyManager.GetLong("ip_account_limit").Item;
        }

        /// <summary>
        /// True if letting this session stay outside the mine would put its IP over its account limit.
        /// Counts OTHER in-world, non-staff accounts on the same IP that are currently outside the mine landblock
        /// and are not themselves in an over-limit grace period. Players inside the mine are never counted.
        /// </summary>
        public static bool IsOverLimit(Session session)
        {
            if (IsExempt(session))
                return false;

            var limit = GetLimit(session.EndPointC2S.Address);

            var outside = NetworkManager.GetSessionsByAddress(session.EndPointC2S.Address)
                .Count(s => s != session
                         && s.AccountId != session.AccountId
                         && s.AccessLevel == AccessLevel.Player
                         && s.Player != null
                         && s.Player.IpOverLimitSince == null
                         && !IsPenLandblock(s.Player.Location.Cell));

            return outside >= limit;
        }

        /// <summary>
        /// Rechecks every IP that has a player in an over-limit grace period. Used when a landblock becomes exempt.
        /// </summary>
        public static void RecheckAllPending()
        {
            var addresses = PlayerManager.GetAllOnline()
                .Where(p => p.IpOverLimitSince != null)
                .Select(p => p.Session?.EndPointC2S?.Address)
                .Where(a => a != null)
                .Distinct()
                .ToList();

            foreach (var address in addresses)
                RecheckPending(address);
        }

        /// <summary>
        /// A slot may have opened on this IP (an account returned to the mine or logged out).
        /// Ask every player on the IP that is in an over-limit grace period to re-check, oldest first.
        /// Each re-check runs on that player's own thread and takes the Gate, so only as many are cleared as there are free slots.
        /// </summary>
        public static void RecheckPending(IPAddress address)
        {
            var pending = NetworkManager.GetSessionsByAddress(address)
                .Where(s => s.Player != null && s.Player.IpOverLimitSince != null)
                .OrderBy(s => s.Player.IpOverLimitSince)
                .Select(s => s.Player)
                .ToList();

            foreach (var player in pending)
            {
                var p = player;
                var chain = new ActionChain();
                chain.AddAction(p, () => p.IpLimitReevaluate());
                chain.EnqueueChain();
            }
        }
    }
}
