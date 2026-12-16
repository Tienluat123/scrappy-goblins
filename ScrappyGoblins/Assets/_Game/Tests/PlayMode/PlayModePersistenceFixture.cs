#if UNITY_EDITOR && !UNITY_SERVER
using System;
using System.IO;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Online.Persistence;

namespace ScrappyGoblins.Tests.PlayMode
{
    /// <summary>
    /// Isolates all PlayMode tests from the user's real Application.persistentDataPath save folder.
    /// </summary>
    [SetUpFixture]
    public sealed class PlayModePersistenceFixture
    {
        private static string _tempRoot;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            ResetToFreshTempDir();
        }

        [OneTimeTearDown]
        public void OneTimeTearDown()
        {
            PersistentDataHost.ResetForTests();
            DeleteTempRoot();
        }

        public static void ResetToFreshTempDir()
        {
            DeleteTempRoot();
            _tempRoot = Path.Combine(Path.GetTempPath(), "sg-playmode-persist-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
            PersistentDataHost.SetForTests(new PersistentDataService(_tempRoot));
        }

        private static void DeleteTempRoot()
        {
            if (!string.IsNullOrEmpty(_tempRoot) && Directory.Exists(_tempRoot))
            {
                try { Directory.Delete(_tempRoot, recursive: true); }
                catch { }
            }
            _tempRoot = null;
        }
    }
}
#endif
