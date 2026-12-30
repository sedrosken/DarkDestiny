namespace ACE.Server.WorldObjects
{
    partial class Creature
    {
        /// <summary>
        /// Forgets the "where can it be hit" tables (Monster_Combat.cs), so edited body parts work without a restart
        /// </summary>
        public static void ClearBodyPartTables() => BPTableCache.Clear();
    }
}
