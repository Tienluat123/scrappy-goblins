using System;
using System.IO;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Online.Persistence;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>
    /// Isolates all EditMode tests from the user's real Application.persistentDataPath save folder.
    /// </summary>
    [SetUpFixture]
    public sealed class EditModePersistenceFixture
    {
        private string _tempRoot;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "sg-editmode-persist-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
            PersistentDataHost.SetForTests(new PersistentDataService(_tempRoot));
        }

        [OneTimeTearDown]
        public void OneTimeTearDown()
        {
            PersistentDataHost.ResetForTests();
            if (!string.IsNullOrEmpty(_tempRoot) && Directory.Exists(_tempRoot))
            {
                try { Directory.Delete(_tempRoot, recursive: true); }
                catch { }
            }
        }
    }
}
