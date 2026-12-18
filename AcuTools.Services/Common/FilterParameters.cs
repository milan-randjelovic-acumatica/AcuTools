using AcuTools.Services.Common;

namespace AcuTools.Models
{
    public class FilterParameters
    {
        public bool ShowFiles { get; set; } = true;
        public bool ShowAspTempFiles { get; set; } = true;
        public bool ShowDatabases { get; set; } = true;
        public bool ShowRegistry { get; set; } = true;
        public bool ShowSnapshots { get; set; } = true;
        public bool ShowCustomizations { get; set; } = true;
        public bool ShowBackups { get; set; } = true;
        public DateTime CutoffDate { get; set; }

        /// <summary>True when the app was installed on or before the cutoff date and has at least one of the shown categories.</summary>
        public bool Matches(IISApp app)
        {
            if (app.InstalledOn.Date > CutoffDate)
                return false;

            return
                ShowDatabases && !string.IsNullOrEmpty(app.DatabaseName) ||
                ShowFiles && !string.IsNullOrEmpty(app.Path) ||
                ShowAspTempFiles && !string.IsNullOrEmpty(app.AspTempFilesPath) ||
                ShowSnapshots && !string.IsNullOrEmpty(app.SnapshotPath) ||
                ShowCustomizations && !string.IsNullOrEmpty(app.CustomizationPath) ||
                ShowBackups && !string.IsNullOrEmpty(app.BackupPath) ||
                ShowRegistry && !string.IsNullOrEmpty(app.RegistryPath);
        }
    }
}
