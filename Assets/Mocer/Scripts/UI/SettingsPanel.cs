using Mocer.Controls;
using Mocer.Save;
using UnityEngine;
using UnityEngine.UI;

namespace Mocer.Hud
{
    /// <summary>
    /// 設定の画面（タイトルと一時停止メニューの両方で使う）。
    ///  ・音量
    ///  ・キーボードのキー配置
    ///  ・ドリフト補助（キーボードのとき、自動でサイドブレーキを一瞬引いてお尻を出す）
    /// 変えた内容はセーブに書き、走っている車にもすぐ反映する。
    /// </summary>
    public class SettingsPanel
    {
        public RectTransform Root { get; private set; }

        /// <summary>「戻る」で閉じたとき。</summary>
        public System.Action Closed;

        Slider volume;
        Text volumeText, keysText;
        Button layoutButton, driftButton, lineButton, backButton;

        public bool Visible => Root != null && Root.gameObject.activeSelf;

        public static SettingsPanel Create(RectTransform canvasRoot)
        {
            var p = new SettingsPanel();
            p.Build(canvasRoot);
            p.Root.gameObject.SetActive(false);
            return p;
        }

        void Build(RectTransform canvasRoot)
        {
            Root = MenuKit.CenterPanel(canvasRoot, 560f, 500f);
            Root.name = "Settings";
            MenuKit.Label(Root, 0, 14, 560, 36, 24, FontStyle.Bold, TextAnchor.MiddleCenter).text = "設定";

            MenuKit.Label(Root, 40, 70, 120, 30, 17, FontStyle.Bold).text = "音量";
            volume = MenuKit.Slider(Root, 150, 74, 280, 0f, 1f, GameProfile.Current.masterVolume, OnVolume);
            volumeText = MenuKit.Label(Root, 444, 70, 80, 30, 17, FontStyle.Normal, TextAnchor.MiddleRight);

            MenuKit.Label(Root, 40, 120, 120, 36, 17, FontStyle.Bold).text = "キー配置";
            layoutButton = MenuKit.Button(Root, 150, 120, 370, 36, "", OnLayout, 15);
            keysText = MenuKit.Label(Root, 150, 160, 370, 90, 13);
            keysText.color = MenuKit.Grey;

            MenuKit.Label(Root, 40, 262, 120, 36, 17, FontStyle.Bold).text = "ドリフト補助";
            driftButton = MenuKit.Button(Root, 150, 262, 370, 36, "", OnDrift, 15);
            Text driftNote = MenuKit.Label(Root, 150, 302, 370, 40, 12);
            driftNote.text = "キーボードのとき、曲がるキーと↑を押し続けると、自動でサイドブレーキを一瞬引いてお尻を出す";
            driftNote.color = MenuKit.Grey;

            MenuKit.Label(Root, 40, 352, 120, 36, 17, FontStyle.Bold).text = "走行ライン";
            lineButton = MenuKit.Button(Root, 150, 352, 370, 36, "", OnLine, 15);
            Text lineNote = MenuKit.Label(Root, 150, 392, 370, 20, 12);
            lineNote.text = "緑=そのまま / 黄=速さを落とす / 赤=ブレーキ（L キーでも切替）";
            lineNote.color = MenuKit.Grey;

            backButton = MenuKit.Button(Root, 180, 438, 200, 44, "戻る", Close, 17);
            MenuKit.LinkVertical(volume, layoutButton, driftButton, lineButton, backButton);
            Refresh();
        }

        public void Show()
        {
            Root.gameObject.SetActive(true);
            volume.SetValueWithoutNotify(GameProfile.Current.masterVolume);
            Refresh();
            MenuKit.Select(volume);
        }

        /// <summary>閉じて、変えた内容をセーブする。</summary>
        public void Close()
        {
            if (!Visible) return;
            GameProfile.Save();
            Root.gameObject.SetActive(false);
            Closed?.Invoke();
        }

        void Refresh()
        {
            PlayerProfile profile = GameProfile.Current;
            volumeText.text = $"{profile.masterVolume * 100f:0}%";
            KeyboardLayout k = KeyboardLayouts.Find(profile.keyboardLayout);
            MenuKit.SetLabel(layoutButton, k.displayName + "  ▶");
            keysText.text = $"ハンドル {KeyboardLayout.DescribePair(k.steerLeft, k.steerRight)}   アクセル {KeyboardLayout.Describe(k.throttle)}\n" +
                            $"ブレーキ {KeyboardLayout.Describe(k.brake)}   サイドブレーキ {KeyboardLayout.Describe(k.handbrake)}\n" +
                            $"クラッチ {KeyboardLayout.Describe(k.clutch)}   （ゲームパッドはいつも同じ）";
            MenuKit.SetLabel(driftButton, profile.driftAssist ? "入（おすすめ）" : "切");
            MenuKit.SetLabel(lineButton, profile.showDrivingLine ? "表示" : "非表示");
        }

        void OnVolume(float value)
        {
            GameProfile.Current.masterVolume = Mathf.Clamp01(value);
            MenuKit.ApplyVolume();
            Refresh();
        }

        void OnLayout()
        {
            PlayerProfile profile = GameProfile.Current;
            profile.keyboardLayout = KeyboardLayouts.Next(KeyboardLayouts.Find(profile.keyboardLayout)).id;
            ApplyToPlayer();
            Refresh();
        }

        void OnLine()
        {
            bool show = !GameProfile.Current.showDrivingLine;
            GameProfile.Current.showDrivingLine = show;
            foreach (DrivingLine line in Object.FindObjectsByType<DrivingLine>(FindObjectsSortMode.None))
                line.SetVisible(show, save: false);
            Refresh();
        }

        void OnDrift()
        {
            GameProfile.Current.driftAssist = !GameProfile.Current.driftAssist;
            ApplyToPlayer();
            Refresh();
        }

        // 走っている車があれば、すぐに新しい設定で操作できるようにする
        static void ApplyToPlayer()
        {
            foreach (PlayerDriverInput input in Object.FindObjectsByType<PlayerDriverInput>(FindObjectsSortMode.None))
                input.ReloadSettings();
        }
    }
}
