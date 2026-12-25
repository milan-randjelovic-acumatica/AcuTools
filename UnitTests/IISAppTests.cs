using AcuTools.Services.Common;

namespace UnitTests
{
    [TestClass]
    public sealed class IISAppTests
    {
        [TestMethod]
        [DataRow("Site", "Site", false)]
        [DataRow("Site", "site", false)]
        [DataRow("Site", "OtherSite", true)]
        [DataRow("Site", "", false)]
        [DataRow("", "OtherSite", false)]
        public void IsDatabaseShared_ComparesDatabaseNameWithInstanceName(string instanceName, string databaseName, bool expected)
        {
            var app = new IISApp { InstanceName = instanceName, DatabaseName = databaseName };

            Assert.AreEqual(expected, app.IsDatabaseShared);
        }
    }
}
