using AcuTools.Models;
using AcuTools.Services.Common;

namespace UnitTests
{
    [TestClass]
    public sealed class FilterParametersTests
    {
        private static readonly DateTime Cutoff = new DateTime(2024, 6, 1);

        private static FilterParameters CreateParameters() => new FilterParameters { CutoffDate = Cutoff };

        private static IISApp App(string name, bool active = true, string path = "p", DateTime? installedOn = null) =>
            new IISApp
            {
                InstanceName = name,
                Active = active,
                Path = path,
                InstalledOn = installedOn ?? new DateTime(2024, 1, 1),
            };

        private static List<string> Filter(FilterParameters parameters, params IISApp[] apps)
            => apps.Where(parameters.Matches).Select(a => a.InstanceName).ToList();

        [TestMethod]
        public void Matches_CutoffDate_ExcludesAppsInstalledAfterCutoffButIncludesCutoffDay()
        {
            var result = Filter(
                CreateParameters(),
                App("Old", installedOn: Cutoff.AddDays(-1)),
                App("OnCutoffDay", installedOn: Cutoff.AddHours(15)),
                App("New", installedOn: Cutoff.AddDays(1)));

            CollectionAssert.AreEquivalent(new[] { "Old", "OnCutoffDay" }, result);
        }

        [TestMethod]
        public void Matches_AppWithNoPaths_IsExcluded()
        {
            CollectionAssert.AreEqual(new[] { "WithPath" }, Filter(CreateParameters(), App("Empty", path: string.Empty), App("WithPath")));
        }

        [TestMethod]
        public void Matches_CategoryHidden_ExcludesAppsThatOnlyHaveThatCategory()
        {
            var parameters = CreateParameters();
            parameters.ShowFiles = false;

            var result = Filter(parameters, App("FilesOnly"), new IISApp { InstanceName = "DbOnly", DatabaseName = "db", InstalledOn = new DateTime(2024, 1, 1) });

            CollectionAssert.AreEqual(new[] { "DbOnly" }, result);
        }

        [TestMethod]
        [DataRow(nameof(IISApp.DatabaseName), nameof(FilterParameters.ShowDatabases))]
        [DataRow(nameof(IISApp.Path), nameof(FilterParameters.ShowFiles))]
        [DataRow(nameof(IISApp.AspTempFilesPath), nameof(FilterParameters.ShowAspTempFiles))]
        [DataRow(nameof(IISApp.SnapshotPath), nameof(FilterParameters.ShowSnapshots))]
        [DataRow(nameof(IISApp.CustomizationPath), nameof(FilterParameters.ShowCustomizations))]
        [DataRow(nameof(IISApp.BackupPath), nameof(FilterParameters.ShowBackups))]
        [DataRow(nameof(IISApp.RegistryPath), nameof(FilterParameters.ShowRegistry))]
        public void Matches_EachCategory_IsGovernedByItsOwnShowFlag(string appProperty, string filterProperty)
        {
            var app = new IISApp { InstanceName = "A", InstalledOn = new DateTime(2024, 1, 1) };
            typeof(IISApp).GetProperty(appProperty)!.SetValue(app, "value");

            var onlyThisCategory = CreateParameters();
            SetCategoryFlags(onlyThisCategory, name => name == filterProperty);
            Assert.IsTrue(onlyThisCategory.Matches(app));

            var everythingElse = CreateParameters();
            SetCategoryFlags(everythingElse, name => name != filterProperty);
            Assert.IsFalse(everythingElse.Matches(app));
        }

        private static void SetCategoryFlags(FilterParameters parameters, Func<string, bool> value)
        {
            var categoryFlags = typeof(FilterParameters).GetProperties()
                .Where(p => p.PropertyType == typeof(bool));

            foreach (var flag in categoryFlags)
            {
                flag.SetValue(parameters, value(flag.Name));
            }
        }
    }
}
