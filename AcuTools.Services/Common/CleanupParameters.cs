namespace AcuTools.Services.Common
{
    /// <summary>The kinds of data a cleanup deletes. The apps to clean are passed to the cleanup methods separately.</summary>
    public class CleanupParameters
    {
        public bool CleanupIISApps { get; set; } = true;
        public bool CleanupFiles { get; set; } = true;
        public bool CleanupAspTemp { get; set; } = true;
        public bool CleanupDatabases { get; set; } = true;
        public bool CleanupRegistry { get; set; } = true;
        public bool CleanupSnapshots { get; set; } = true;
        public bool CleanupCustomizations { get; set; } = true;
        public bool CleanupBackups { get; set; } = true;
    }
}
