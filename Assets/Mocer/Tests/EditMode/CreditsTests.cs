using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Mocer.Hud;
using NUnit.Framework;
using UnityEngine;

namespace Mocer.Tests
{
    /// <summary>
    /// クレジットの画面（CreditsPanel）に載せる素材とライセンスの文を確かめる。
    /// ほかの人の素材を足したのに、クレジットに足し忘れることを防ぐ（リリースの前に必ず要るもの）。
    /// </summary>
    public class CreditsTests
    {
        static string Normalize(string s) => s.Replace("\r\n", "\n").Trim();

        [Test]
        public void どの素材もライセンスの全文が読めて_著作権の行とライセンスの名前が入っている()
        {
            Assert.GreaterOrEqual(CreditsPanel.Entries.Length, 5);
            foreach (CreditsPanel.Entry e in CreditsPanel.Entries)
            {
                string full = CreditsPanel.LoadText(e);
                Assert.IsNotNull(full, $"{e.title} のライセンスの全文（Resources/{e.file}）が読める");
                foreach (string line in e.copyright.Split('\n'))
                    StringAssert.Contains(line, full, $"{e.title} の著作権の行が、全文の中にある");
                if (e.license.StartsWith("SIL"))
                    StringAssert.Contains("SIL Open Font License, Version 1.1", full, $"{e.title} は SIL OFL 1.1");
                else
                    StringAssert.StartsWith("MIT License", full, $"{e.title} は MIT ライセンス");
                Assert.Less(full.Length, CreditsPanel.MaxCharsPerText, $"{e.title} の全文は、1 つの Text で描ける長さ");
                Assert.IsFalse(string.IsNullOrEmpty(e.use), $"{e.title} の使っている所が書いてある");
            }
        }

        [Test]
        public void ゲームに入れた全文は_元のライセンスのファイルと同じ()
        {
            // Rocketbox: 3D モデルと一緒に置いてある LICENSE.md を写したもの
            string rocketbox = File.ReadAllText("Assets/Mocer/ThirdParty/Rocketbox/LICENSE.md");
            Assert.AreEqual(Normalize(rocketbox), Normalize(Resources.Load<TextAsset>("Licenses/MIT_Rocketbox").text),
                "Rocketbox の全文が、元の LICENSE.md と同じ");

            // UniGLTF: Unity が取り込んだ部品の中の LICENSE.md を写したもの
            var gltf = UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/com.vrmc.gltf/package.json");
            Assert.IsNotNull(gltf, "UniGLTF の部品が取り込まれている");
            string gltfLicense = File.ReadAllText(Path.Combine(gltf.resolvedPath, "LICENSE.md"));
            Assert.AreEqual(Normalize(gltfLicense), Normalize(Resources.Load<TextAsset>("Licenses/MIT_UniGLTF").text),
                "UniGLTF の全文が、部品の中の LICENSE.md と同じ");

            // UniVRM の全文は、部品の中に無い（GitHub の vrm-c/UniVRM の v0.131.4 の LICENSE.txt を写した）。
            // 版を上げたときに取り込み先が変わっていないかだけ確かめる
            var vrm = UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/com.vrmc.vrm/package.json");
            Assert.IsNotNull(vrm, "UniVRM の部品が取り込まれている");
            Assert.AreEqual("VRM Consortium", vrm.author.name, "UniVRM の作者が、全文の著作権の行と同じ");
        }

        [Test]
        public void 取り込んだ部品とThirdPartyのフォルダは_全部クレジットに載っている()
        {
            // Packages/manifest.json の、Unity のもの（com.unity.）以外の部品
            string manifest = File.ReadAllText("Packages/manifest.json");
            var packages = Regex.Matches(manifest, "\"(com\\.(?!unity\\.)[^\"]+)\"\\s*:")
                .Cast<Match>().Select(m => m.Groups[1].Value).ToArray();
            Assert.IsNotEmpty(packages, "UniVRM などの部品が見つかる");
            foreach (string p in packages)
                Assert.IsTrue(CreditsPanel.Entries.Any(e => e.package == p), $"部品 {p} がクレジットに載っている（CreditsPanel.Entries に足す）");

            // Assets/Mocer/ThirdParty の中のフォルダ（ほかの人の素材の置き場所）
            foreach (string dir in Directory.GetDirectories("Assets/Mocer/ThirdParty"))
            {
                string name = Path.GetFileName(dir);
                Assert.IsTrue(CreditsPanel.Entries.Any(e => e.folder == name), $"素材のフォルダ {name} がクレジットに載っている（CreditsPanel.Entries に足す）");
            }

            // Resources/Fonts のフォント（.ttf / .otf）は、どれも OFL の全文がそばにある
            foreach (string font in Directory.GetFiles("Assets/Mocer/Resources/Fonts").Where(f => f.EndsWith(".ttf") || f.EndsWith(".otf")))
            {
                string family = Path.GetFileNameWithoutExtension(font).Split('-')[0];
                Assert.IsTrue(CreditsPanel.Entries.Any(e => e.file == "Fonts/OFL_" + family), $"フォント {family} がクレジットに載っている");
            }
        }
    }
}
