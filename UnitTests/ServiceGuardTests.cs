using AcuTools.Services;
using AcuTools.Services.Common;
using AcuTools.Services.Database;
using AcuTools.Services.IIS;
using AcuTools.Services.Registry;

namespace UnitTests
{
    // These tests only cover the guard paths that must not touch SQL Server, IIS or the registry.
    [TestClass]
    public sealed class DatabaseManagerTests
    {
        private const string UnusableConnectionString = "this is not a valid connection string";

        [TestMethod]
        public void Cleanup_DatabaseCleanupDisabled_DoesNotConnect()
        {
            var progress = new ListProgress();
            var parameters = new CleanupParameters { CleanupDatabases = false };
            var apps = new[] { new IISApp { DatabaseName = "Db", DatabaseConnectionString = UnusableConnectionString } };

            new DatabaseManager(progress).Cleanup(apps, parameters);

            Assert.IsEmpty(progress);
        }

        [TestMethod]
        public void Cleanup_AppsWithoutDatabase_AreSkipped()
        {
            var progress = new ListProgress();
            var apps = new[] { new IISApp { InstanceName = "A", DatabaseName = string.Empty, DatabaseConnectionString = UnusableConnectionString } };

            new DatabaseManager(progress).Cleanup(apps, new CleanupParameters());

            Assert.IsEmpty(progress);
        }

        [TestMethod]
        public void Cleanup_InvalidConnectionString_ReportsStartAndThrows()
        {
            var progress = new ListProgress();
            var apps = new[] { new IISApp { DatabaseName = "Db", DatabaseConnectionString = UnusableConnectionString } };

            Assert.Throws<ArgumentException>(() => new DatabaseManager(progress).Cleanup(apps, new CleanupParameters()));

            Assert.Contains("Deleting SQL database 1/1: Db", progress.Messages);
            Assert.IsFalse(progress.Any(m => m.StartsWith("Successfully")));
        }

        [TestMethod]
        public void ResetPassword_AppsWithoutDatabase_AreSkipped()
        {
            var progress = new ListProgress();
            var apps = new[] { new IISApp { InstanceName = "A", DatabaseConnectionString = UnusableConnectionString } };

            new DatabaseManager(progress).ResetPassword(apps);

            Assert.IsEmpty(progress);
        }

        [TestMethod]
        public void ResetPassword_NoApps_DoesNothing()
        {
            new DatabaseManager().ResetPassword(Array.Empty<IISApp>());
        }
    }

    [TestClass]
    public sealed class IISManagerTests
    {
        [TestMethod]
        public void Cleanup_IISCleanupDisabled_DoesNotStopOrStartIIS()
        {
            var progress = new ListProgress();

            new IISManager(progress).Cleanup(Array.Empty<IISApp>(), new CleanupParameters { CleanupIISApps = false });

            Assert.IsEmpty(progress);
        }

        [TestMethod]
        public void Constructor_AcceptsNullProgressHandler()
        {
            new IISManager(null).Cleanup(Array.Empty<IISApp>(), new CleanupParameters { CleanupIISApps = false });
        }
    }

    [TestClass]
    public sealed class RegistryManagerTests
    {
        [TestMethod]
        public void Cleanup_RegistryCleanupDisabled_DoesNothing()
        {
            var progress = new ListProgress();
            var parameters = new CleanupParameters { CleanupRegistry = false };
            var apps = new[] { new IISApp { InstanceName = "A", RegistryPath = @"SOFTWARE\ACUMATICA ERP\A" } };

            new RegistryManager(progress).Cleanup(apps, parameters);

            Assert.IsEmpty(progress);
        }

        [TestMethod]
        [DataRow("")]
        [DataRow(null)]
        public void OpenInRegedit_EmptyPath_ReportsNotFound(string? path)
        {
            var progress = new ListProgress();

            new RegistryManager(progress).OpenInRegedit(path!);

            CollectionAssert.AreEqual(new[] { "Registry path not found." }, progress.Messages);
        }
    }
}
