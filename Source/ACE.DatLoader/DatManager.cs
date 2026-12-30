using System;
using System.IO;

using log4net;

namespace ACE.DatLoader
{
    public static class DatManager
    {
        private static readonly ILog log = LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        private static string datFile;

        private static int count;

        // End of retail Iteration versions.
        public static string CLIENT_VERSION_STRING = "1802";
        private static int ITERATION_CELL = 982;
        private static int ITERATION_PORTAL = 2072;
        private static int ITERATION_HIRES = 497;
        private static int ITERATION_LANGUAGE = 994;

        public static string INFILTRATION_CLIENT_VERSION_STRING = "i104";
        private static int INFILTRATION_ITERATION_CELL = 10001;
        private static int INFILTRATION_ITERATION_PORTAL = 10006;
        private static int INFILTRATION_ITERATION_HIRES = 497;
        private static int INFILTRATION_ITERATION_LANGUAGE = 10002;

        public static string CUSTOMDM_CLIENT_VERSION_STRING = "c118";
        private static int CUSTOMDM_ITERATION_CELL = 20011;
        private static int CUSTOMDM_ITERATION_PORTAL = 20044;
        private static int CUSTOMDM_ITERATION_HIRES = 497;
        private static int CUSTOMDM_ITERATION_LANGUAGE = 20011;
        public static CellDatDatabase CellDat { get; private set; }

        public static PortalDatDatabase PortalDat { get; private set; }
        public static DatDatabase HighResDat { get; private set; }
        public static LanguageDatDatabase LanguageDat { get; private set; }

        private static string datDirectory;

        private static string GetFileName(DatDatabaseType type) => type == DatDatabaseType.Cell ? "client_cell_1.dat" : "client_portal.dat";

        /// <summary>
        /// Opens and checks the file waiting in the "new" folder inside the dat folder. Returns null and an error if it can't be used.
        /// </summary>
        public static DatDatabase OpenNewDat(DatDatabaseType type, out string error)
        {
            error = null;

            var path = Path.Combine(datDirectory, "new", GetFileName(type));
            if (!File.Exists(path))
            {
                error = $"Put the new file here first: {path}";
                return null;
            }

            DatDatabase current = type == DatDatabaseType.Cell ? (DatDatabase)CellDat : PortalDat;
            DatDatabase dat = null;

            try
            {
                if (type == DatDatabaseType.Cell)
                    dat = new CellDatDatabase(path, true);
                else
                    dat = new PortalDatDatabase(path, true);

                if (dat.Header.DataSet != type)
                    error = $"{path} is not a {type} dat.";
                else if (dat.AllFiles.Count < current.AllFiles.Count * 0.9)
                    error = $"The new file only has {dat.AllFiles.Count:N0} entries, the current one has {current.AllFiles.Count:N0}. It looks damaged.";
                else if (dat.Iteration < current.Iteration)
                    error = $"The new file is iteration {dat.Iteration}, older than the current {current.Iteration}.";
            }
            catch (Exception ex)
            {
                error = $"Could not open {path}: {ex.Message}";
            }

            if (error == null)
                return dat;

            dat?.Close();

            // a dat that failed while opening still holds the file until it is collected
            GC.Collect();
            GC.WaitForPendingFinalizers();
            return null;
        }

        /// <summary>
        /// Moves the current file to the "old" folder, moves the new one into its place and starts using it.
        /// Throws, with the current dat still in place and in use, if the files can't be moved.
        /// </summary>
        public static string UseNewDat(DatDatabaseType type, DatDatabase dat)
        {
            DatDatabase current = type == DatDatabaseType.Cell ? (DatDatabase)CellDat : PortalDat;

            var live = Path.Combine(datDirectory, GetFileName(type));
            var oldDirectory = Path.Combine(datDirectory, "old");
            var backup = Path.Combine(oldDirectory, $"{Path.GetFileNameWithoutExtension(live)}_{current.Iteration}_{DateTime.Now:yyyyMMdd_HHmmss}.dat");

            Directory.CreateDirectory(oldDirectory);
            File.Move(live, backup);
            try
            {
                File.Move(dat.FilePath, live);
            }
            catch
            {
                File.Move(backup, live);
                throw;
            }

            // the old dat is not closed here, something may still be reading from it
            current.FilePath = backup;
            dat.FilePath = live;

            if (type == DatDatabaseType.Cell)
                CellDat = (CellDatDatabase)dat;
            else
                PortalDat = (PortalDatDatabase)dat;

            log.Info($"Now using a new {GetFileName(type)}, containing {dat.AllFiles.Count} records, iteration {dat.Iteration} (was {current.Iteration}). Old file: {backup}");
            return backup;
        }

        public static void Initialize(string datFileDirectory, bool keepOpen = false, bool loadCell = true)
        {
            int cellExpectedIteration;
            int portalExpectedIteration;
            int highResExpectedIteration;
            int languageExpectedIteration;

            switch (Common.ConfigManager.Config.Server.WorldRuleset)
            {
                default:
                case Common.Ruleset.EoR:
                    cellExpectedIteration = ITERATION_CELL;
                    portalExpectedIteration = ITERATION_PORTAL;
                    highResExpectedIteration = ITERATION_HIRES;
                    languageExpectedIteration = ITERATION_LANGUAGE;
                    break;
                case Common.Ruleset.Infiltration:
                    cellExpectedIteration = INFILTRATION_ITERATION_CELL;
                    portalExpectedIteration = INFILTRATION_ITERATION_PORTAL;
                    highResExpectedIteration = INFILTRATION_ITERATION_HIRES;
                    languageExpectedIteration = INFILTRATION_ITERATION_LANGUAGE;
                    break;
                case Common.Ruleset.CustomDM:
                    cellExpectedIteration = CUSTOMDM_ITERATION_CELL;
                    portalExpectedIteration = CUSTOMDM_ITERATION_PORTAL;
                    highResExpectedIteration = CUSTOMDM_ITERATION_HIRES;
                    languageExpectedIteration = CUSTOMDM_ITERATION_LANGUAGE;
                    break;
            }

            var datDir = Path.GetFullPath(Path.Combine(datFileDirectory));
            datDirectory = datDir;

            if (loadCell)
            {
                try
                {
                    datFile = Path.Combine(datDir, "client_cell_1.dat");
                    CellDat = new CellDatDatabase(datFile, keepOpen);
                    count = CellDat.AllFiles.Count;
                    log.Info($"Successfully opened {datFile} file, containing {count} records, iteration {CellDat.Iteration}");
                    if (CellDat.Iteration != cellExpectedIteration)
                        log.Warn($"{datFile} iteration {CellDat.Iteration} does not match expected version of {cellExpectedIteration}.");
                }
                catch (FileNotFoundException ex)
                {
                    log.Error($"An exception occured while attempting to open {datFile} file!  This needs to be corrected in order for Landblocks to load!");
                    log.Error($"Exception: {ex.Message}");
                }
            }

            try
            {
                datFile = Path.Combine(datDir, "client_portal.dat");
                PortalDat = new PortalDatDatabase(datFile, keepOpen);
                count = PortalDat.AllFiles.Count;
                log.Info($"Successfully opened {datFile} file, containing {count} records, iteration {PortalDat.Iteration}");
                if (PortalDat.Iteration != portalExpectedIteration)
                    log.Warn($"{datFile} iteration {PortalDat.Iteration} does not match expected version of {portalExpectedIteration}.");
            }
            catch (FileNotFoundException ex)
            {
                log.Error($"An exception occured while attempting to open {datFile} file!\n\n *** Please check your 'DatFilesDirectory' setting in the config.js file. ***\n *** ACE will not run properly without this properly configured! ***\n");
                log.Error($"Exception: {ex.Message}");
            }

            // Load the client_highres.dat file. This is not required for ACE operation, so no exception needs to be generated.
            datFile = Path.Combine(datDir, "client_highres.dat");
            if (File.Exists(datFile))
            {
                HighResDat = new DatDatabase(datFile, keepOpen);
                count = HighResDat.AllFiles.Count;
                log.Info($"Successfully opened {datFile} file, containing {count} records, iteration {HighResDat.Iteration}");
                if (HighResDat.Iteration != highResExpectedIteration)
                    log.Warn($"{datFile} iteration {HighResDat.Iteration} does not match expected iteration version of {highResExpectedIteration}.");
            }

            try
            {
                datFile = Path.Combine(datDir, "client_local_English.dat");
                LanguageDat = new LanguageDatDatabase(datFile, keepOpen);
                count = LanguageDat.AllFiles.Count;
                log.Info($"Successfully opened {datFile} file, containing {count} records, iteration {LanguageDat.Iteration}");
                if (LanguageDat.Iteration != languageExpectedIteration)
                    log.Warn($"{datFile} iteration {LanguageDat.Iteration} does not match expected version of {languageExpectedIteration}.");
            }
            catch (FileNotFoundException ex)
            {
                log.Error($"An exception occured while attempting to open {datFile} file!\n\n *** Please check your 'DatFilesDirectory' setting in the config.json file. ***\n *** ACE will not run properly without this properly configured! ***\n");
                log.Error($"Exception: {ex.Message}");
            }
        }
    }
}
