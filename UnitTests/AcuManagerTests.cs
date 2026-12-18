using AcuTools.Models;
using AcuTools.Services;
using AcuTools.Services.Common;
using System.Reflection;

namespace UnitTests
{
    [TestClass]
    public sealed class AcuManagerTests
    {
        private static AcuManager CreateManager(params ICleanupService[] services) => new AcuManager(services);

        private static AcuManager CreateManagerWithApps(params IISApp[] apps)
        {
            var manager = CreateManager(new FakeCleanupService());
            typeof(AcuManager)
                .GetField("_apps", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(manager, apps.ToList());
            return manager;
        }

        private static IISApp App(string name, bool active = true, string path = "p", DateTime? installedOn = null) =>
            new IISApp
            {
                InstanceName = name,
                Active = active,
                Path = path,
                InstalledOn = installedOn ?? new DateTime(2024, 1, 1),
            };

        private static List<string> Names(IAppsCollection collection) => collection.ToList().Select(a => a.InstanceName).ToList();

        [TestMethod]
        public void Constructor_CreatesDefaultParameters()
        {
            var manager = new AcuManager(Array.Empty<ICleanupService>());

            Assert.IsNotNull(manager.CleanupParameters);
            Assert.IsEmpty(manager.ToList());
        }

        [TestMethod]
        public void GetAllInstances_ReturnsSameInstanceForChaining()
        {
            var manager = CreateManager(new FakeCleanupService());

            Assert.AreSame(manager, manager.GetAllInstances());
        }

        [TestMethod]
        public void GetAllInstances_UsesItsOwnParametersForEveryService()
        {
            var first = new FakeCleanupService();
            var second = new FakeCleanupService();
            var manager = CreateManager(first, second);

            manager.GetAllInstances();

            var scanParameters = first.GetAppsForCleanupCalls.Single();
            Assert.AreNotSame(manager.CleanupParameters, scanParameters);
            Assert.AreSame(scanParameters, second.GetAppsForCleanupCalls.Single());
        }

        [TestMethod]
        public void GetAllInstances_DoesNotChangeAppsSelectedForCleanup()
        {
            var selected = App("Selected");
            var manager = CreateManager(new FakeCleanupService(App("Selected"), App("Other"), App("Another")));
            manager.CleanupParameters.Apps = new List<IISApp> { selected };

            manager.GetAllInstances();

            CollectionAssert.AreEqual(new[] { selected }, manager.CleanupParameters.Apps.ToList());
        }

        [TestMethod]
        public void GetAllInstances_MergesAppsFromAllServicesDistinctByInstanceName()
        {
            var fromFirst = App("A");
            var fromSecond = App("B");
            var duplicateOfA = App("A");
            var manager = CreateManager(
                new FakeCleanupService(fromFirst, fromSecond),
                new FakeCleanupService(duplicateOfA, App("C")));

            var result = manager.GetAllInstances().ToList();

            CollectionAssert.AreEquivalent(new[] { "A", "B", "C" }, result.Select(a => a.InstanceName).ToList());
            Assert.AreSame(fromFirst, result.Single(a => a.InstanceName == "A"));
        }

        [TestMethod]
        public void GetAllInstances_IgnoresAppsAlreadyInCleanupParameters()
        {
            var manager = CreateManager(new FakeCleanupService(App("New")));
            manager.CleanupParameters.Apps = new[] { App("Existing") };

            var result = manager.GetAllInstances().ToList();

            CollectionAssert.AreEqual(new[] { "New" }, result.Select(a => a.InstanceName).ToList());
        }

        [TestMethod]
        public void GetAllInstances_ServicesReturnNothing_YieldsEmptyList()
        {
            var manager = CreateManager(new FakeCleanupService(), new FakeCleanupService());

            Assert.IsEmpty(manager.GetAllInstances().ToList());
        }

        [TestMethod]
        public void OrderBy_SortsUsingKeySelector()
        {
            var manager = CreateManagerWithApps(App("C"), App("A"), App("B"));

            CollectionAssert.AreEqual(new[] { "A", "B", "C" }, Names(manager.OrderBy(a => a.InstanceName)));
        }

        [TestMethod]
        public void AddRowNumbers_AssignsSequentialIdsStartingAtOneInCurrentOrder()
        {
            var manager = CreateManagerWithApps(App("C"), App("A"), App("B"));

            var result = manager.OrderBy(a => a.InstanceName).AddRowNumbers().ToList();

            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, result.Select(a => a.Id).ToList());
            CollectionAssert.AreEqual(new[] { "A", "B", "C" }, result.Select(a => a.InstanceName).ToList());
        }

        [TestMethod]
        public void FluentChain_OrderNumber_ProducesExpectedList()
        {
            var manager = CreateManagerWithApps(App("Z"), App("A"));

            var result = manager.OrderBy(a => a.InstanceName).AddRowNumbers().ToList();

            CollectionAssert.AreEqual(new[] { "A", "Z" }, result.Select(a => a.InstanceName).ToList());
            CollectionAssert.AreEqual(new[] { 1, 2 }, result.Select(a => a.Id).ToList());
        }

        [TestMethod]
        public void Cleanup_InvokesCleanupOnEveryServiceWithCleanupParameters()
        {
            var first = new FakeCleanupService();
            var second = new FakeCleanupService();
            var manager = CreateManager(first, second);

            manager.Cleanup(new[] { App("A") });

            Assert.AreSame(manager.CleanupParameters, first.CleanupCalls.Single());
            Assert.AreSame(manager.CleanupParameters, second.CleanupCalls.Single());
        }

        [TestMethod]
        public void Cleanup_CleansExactlyTheGivenApps()
        {
            var service = new FakeCleanupService();
            var manager = CreateManager(service);
            manager.CleanupParameters.Apps = new List<IISApp> { App("Stale") };
            var given = new[] { App("A"), App("B") };

            manager.Cleanup(given);

            CollectionAssert.AreEqual(given, service.CleanupCalls.Single().Apps.ToList());
        }

        [TestMethod]
        public void Cleanup_ReplacingCleanupParametersMidRun_StillUsesTheOriginalForEveryService()
        {
            var original = new CleanupParameters();
            AcuManager? manager = null;
            var first = new FakeCleanupService { OnCleanup = () => manager!.CleanupParameters = new CleanupParameters { Apps = new List<IISApp> { App("Everything") } } };
            var second = new FakeCleanupService();
            manager = CreateManager(first, second);
            manager.CleanupParameters = original;
            var selected = App("Selected");

            manager.Cleanup(new[] { selected });

            Assert.AreSame(original, first.CleanupCalls.Single());
            Assert.AreSame(original, second.CleanupCalls.Single());
            CollectionAssert.AreEqual(new[] { selected }, original.Apps.ToList());
        }
    }
}
