using System.IO;
using NUnit.Framework;
using Mocer.Save;
using UnityEngine;

namespace Mocer.Tests
{
    /// <summary>テストの間は、セーブデータを一時的な場所に書く（本物のセーブデータを書き換えないため）。</summary>
    [SetUpFixture]
    public class TestProfileIsolationEditMode
    {
        [OneTimeSetUp]
        public void Before()
        {
            string path = Path.Combine(Application.temporaryCachePath, "test_save_editmode.json");
            if (File.Exists(path)) File.Delete(path);
            GameProfile.PathOverride = path;
        }

        [OneTimeTearDown]
        public void After()
        {
            GameProfile.PathOverride = null;
        }
    }
}
