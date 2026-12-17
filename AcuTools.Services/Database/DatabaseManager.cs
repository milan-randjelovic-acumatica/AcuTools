using AcuTools.Services.Common;
using Microsoft.Data.SqlClient;

namespace AcuTools.Services.Database
{
    public class DatabaseManager : ICleanupService
    {
        private readonly List<string> ConnectionStrings = new List<string>()
        {
            @"Server=(localdb)\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=True;",
            @"Server=localhost;Integrated Security=true;TrustServerCertificate=True;",
        };

        private readonly IProgress<string>? _progressHandler;

        /// <summary>
        /// Creates a manager that does not report progress.
        /// </summary>
        public DatabaseManager()
        {
        }

        /// <summary>
        /// Creates a manager that reports the progress of its operations to <paramref name="progressHandler"/>.
        /// </summary>
        public DatabaseManager(IProgress<string> progressHandler)
        {
            _progressHandler = progressHandler;
        }

        /// <summary>
        /// Lists the databases of every configured SQL Server instance (LocalDB and localhost) together with their creation date and Acumatica version.
        /// Only the database related properties of the returned apps are filled in.
        /// </summary>
        public IEnumerable<IISApp> GetAllApps()
        {
            var result = new List<IISApp>();

            foreach (var connectionString in ConnectionStrings)
            {
                using (var connection = new SqlConnection(connectionString))
                {
                    connection.Open();

                    var command = new SqlCommand("SELECT name, create_date FROM sys.databases ORDER BY name;", connection);

                    using (var reader = command.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            var databaseName = reader.GetString(0);
                            if (string.IsNullOrEmpty(databaseName))
                                continue;

                           var version = GetDatabaseVersion(connectionString, databaseName) ?? string.Empty;

                            result.Add(new IISApp
                            {
                                InstanceName = string.Empty,
                                DatabaseName = databaseName,
                                DatabaseConnectionString = connectionString,
                                DatabaseVersion = version,
                                Path = string.Empty,
                                RootPath = string.Empty,
                                AspTempFilesPath = string.Empty,
                                CustomizationPath = string.Empty,
                                SnapshotPath = string.Empty,
                                BackupPath = string.Empty,
                                RegistryPath = string.Empty,
                                Active = false,
                                InstalledOn = reader.GetDateTime(1),
                            });
                        }
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Reads the Acumatica version stored in the Version table of the database. Returns null when the table cannot be read, e.g. for non Acumatica databases.
        /// </summary>
        private string? GetDatabaseVersion(string connectionString, string databaseName)
        {
            try
            {
                using (var connection = new SqlConnection($"{connectionString};Initial Catalog={databaseName}"))
                {
                    connection.Open();
                    var command = new SqlCommand($"SELECT Version.Version FROM Version;", connection);
                    var version = command.ExecuteScalar()?.ToString();
                    return version;
                }
            }
            catch (Exception ex) 
            {
                return null;
            }
        }

        /// <summary>
        /// Lists the non standard databases as cleanup candidates. A database matching the instance name of an app in <paramref name="cleanupParameters"/>
        /// updates and reuses that app; any other database is returned as a new app named after the database.
        /// </summary>
        public IEnumerable<IISApp> GetAppsForCleanup(CleanupParameters cleanupParameters)
        {
            var result = new List<IISApp>();

            var sqlDatabases = GetAllApps()
                              .ExcludeStandardSqlDatabases();

            foreach (var sqlDatabase in sqlDatabases)
            {
                var existingApp = cleanupParameters.Apps.FirstOrDefault(app => app.InstanceName == sqlDatabase.DatabaseName);
                if (existingApp != null)
                {
                    existingApp.InstanceName = existingApp.InstanceName != string.Empty ? existingApp.InstanceName : sqlDatabase.DatabaseName;
                    existingApp.DatabaseName = sqlDatabase.DatabaseName;
                    existingApp.DatabaseConnectionString = sqlDatabase.DatabaseConnectionString;
                    existingApp.InstalledOn = existingApp.InstalledOn == DateTime.MinValue ? sqlDatabase.InstalledOn : existingApp.InstalledOn;
                    existingApp.DatabaseVersion = sqlDatabase.DatabaseVersion;
                    result.Add(existingApp);
                }
                else
                {
                    result.Add(new IISApp
                    {
                        InstanceName = sqlDatabase.DatabaseName,
                        DatabaseName = sqlDatabase.DatabaseName,
                        DatabaseConnectionString = sqlDatabase.DatabaseConnectionString,
                        DatabaseVersion = sqlDatabase.DatabaseVersion,
                        Path = string.Empty,
                        RootPath = string.Empty,
                        AspTempFilesPath = string.Empty,
                        SnapshotPath = string.Empty,
                        CustomizationPath = string.Empty,
                        BackupPath = string.Empty,
                        RegistryPath = string.Empty,
                        Active = false,
                        InstalledOn = sqlDatabase.InstalledOn,
                    });
                }
            }

            return result;
        }

        /// <summary>
        /// Drops the database of every app in <paramref name="cleanupParameters"/> that has one, disconnecting other users first.
        /// Does nothing unless database cleanup is enabled.
        /// </summary>
        public void Cleanup(CleanupParameters cleanupParameters, CancellationToken cancellationToken = default)
        {
            if (!cleanupParameters.CleanupDatabases)
            {
                return;
            }

            int i = 1;
            foreach (var iisApp in cleanupParameters.Apps)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!string.IsNullOrEmpty(iisApp.DatabaseName))
                {
                    _progressHandler?.Report($"Deleting SQL database {i++}/{cleanupParameters.Apps.Count()}: {iisApp.DatabaseName}");
                    using (var connection = new SqlConnection(iisApp.DatabaseConnectionString))
                    {
                        connection.Open();
                        var command = new SqlCommand(
                            $"ALTER DATABASE [{iisApp.DatabaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;" +
                            $"DROP DATABASE [{iisApp.DatabaseName}];", connection);
                        command.ExecuteNonQuery();
                    }
                    _progressHandler?.Report($"Successfully deleted SQL database: {iisApp.DatabaseName}");
                }
            }
        }

        /// <summary>
        /// Resets the password of the users in the database of every app in <paramref name="cleanupParameters"/> to <paramref name="newPassword"/>,
        /// relaxes the password policy, unlocks the accounts and deactivates scheduled automation and push notification hooks.
        /// </summary>
        public void ResetPassword(CleanupParameters cleanupParameters, string newPassword = "123")
        {
            int i = 1;
            foreach (var iisApp in cleanupParameters.Apps)
            {
                if (!string.IsNullOrEmpty(iisApp.DatabaseName))
                {
                    _progressHandler?.Report($"Resetting password for SQL database {i++}/{cleanupParameters.Apps.Count()}: {iisApp.DatabaseName}");
                    using (var connection = new SqlConnection($"{iisApp.DatabaseConnectionString};Initial Catalog={iisApp.DatabaseName}"))
                    {
                        connection.Open();
                        var command = new SqlCommand(
                            $"update PreferencesSecurity set PasswordMinLength = 3, PasswordComplexity = 0, PasswordSecurityType = 0;" +
                            $"update users set password = '{newPassword}', PasswordChangeOnNextLogin =0, Guest = 0, FailedPasswordAttemptCount = 0, PasswordNeverExpires = 1,LockedOutDate=NULL,LastLockedOutDate=NULL,FailedPasswordAnswerAttemptCount=0,FailedPasswordAttemptWindowStart=NULL,PasswordRecoveryExpirationDate=NULL,IsApproved = 1 where source = 0;" +
                            $"UPDATE AUSchedule SET IsActive =  0;" +
                            $"update PushNotificationsHook set Active = 0", connection);
                        command.ExecuteNonQuery();
                    }
                    _progressHandler?.Report($"Password reset successfully for SQL database: {iisApp.DatabaseName}");
                }
            }
        }
    }
}
