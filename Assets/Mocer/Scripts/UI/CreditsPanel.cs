using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Mocer.Hud
{
    /// <summary>
    /// クレジットの画面（タイトルの「クレジット」から開く）。
    /// ゲームに入れている、ほかの人の作ったもの（フォント・3D の人・プログラムの部品）と、
    /// それぞれのライセンス（使ってよい条件）を見せる。
    /// フォントの SIL OFL も、MIT ライセンスも「著作権の表示とライセンスの文を、配るものに含めること」が条件なので、
    /// 著作権の行とライセンスの全文を、ゲームの中で読めるようにしておく（リリースの前に必ず要るもの）。
    ///
    /// 全文は Resources のテキスト（Fonts/OFL_*.txt・Licenses/MIT_*.txt）から読む。打ち直さないので、写し間違いが起きない。
    /// 長い文なので、枠の中を ↑↓（W/S・スティック・十字キー）、PageUp/PageDown、Home/End、マウスのホイールで読み進める。
    /// 素材を足したら、下の Entries に 1 行足す（足し忘れは EditMode のテスト CreditsTests が見つける）。
    /// </summary>
    public class CreditsPanel
    {
        /// <summary>クレジットに載せる 1 つの素材。</summary>
        public struct Entry
        {
            public string title;      // 素材の名前
            public string use;        // ゲームのどこで使っているか
            public string license;    // ライセンスの名前
            public string copyright;  // 著作権の行（全文の先頭にあるものと同じ。改行で複数）
            public string file;       // ライセンスの全文（Resources の中の場所。拡張子なし）
            public string package;    // Packages/manifest.json で取り込んでいる部品なら、その名前（無ければ null）
            public string folder;     // Assets/Mocer/ThirdParty の中のフォルダなら、その名前（無ければ null）
        }

        /// <summary>クレジットに載せる素材の一覧（README.md の「ライセンス」の表と合わせる）。</summary>
        public static readonly Entry[] Entries =
        {
            new Entry
            {
                title = "Noto Sans JP",
                use = "画面の字（本文と数字）",
                license = "SIL Open Font License 1.1",
                copyright = "Copyright 2014-2021 Adobe (http://www.adobe.com/), with Reserved Font Name 'Source'",
                file = "Fonts/OFL_NotoSansJP",
            },
            new Entry
            {
                title = "Dela Gothic One",
                use = "大きな見出しの字",
                license = "SIL Open Font License 1.1",
                copyright = "Copyright 2020 The Dela Gothic Project Authors (https://github.com/syakuzen/DelaGothic)",
                file = "Fonts/OFL_DelaGothicOne",
            },
            new Entry
            {
                title = "Microsoft Rocketbox Avatar Library",
                use = "ゼロヨンのスターターの人の 3D モデル（Female_Adult_05・Pilot_Female_01。画像の形式と大きさを変えた）",
                license = "MIT License",
                copyright = "Copyright (c) 2020 Microsoft",
                file = "Licenses/MIT_Rocketbox",
                folder = "Rocketbox",
            },
            new Entry
            {
                title = "UniVRM（VRM-1.0）",
                use = "人物の 3D モデル（VRM の形式）を読む部品。人物の絵を作るのに使う",
                license = "MIT License",
                copyright = "Copyright (c) 2020 VRM Consortium\nCopyright (c) 2018 Masataka SUMI for MToon",
                file = "Licenses/MIT_UniVRM",
                package = "com.vrmc.vrm",
            },
            new Entry
            {
                title = "UniGLTF",
                use = "3D モデル（glTF の形式）を読む部品（UniVRM の一部）",
                license = "MIT License",
                copyright = "Copyright (c) 2018 ousttrue",
                file = "Licenses/MIT_UniGLTF",
                package = "com.vrmc.gltf",
            },
        };

        // 枠の大きさ（1280×720 の画面が基準）
        public const float Width = 900f, Height = 640f;
        const float Pad = 28f;          // 枠の左右の余白
        const float ViewTop = 62f;      // 読む欄の上の端（見出しの下）
        const float ViewBottom = 76f;   // 読む欄の下の余白（「戻る」のボタンの分）
        const float BarWidth = 6f;      // 右の、いまどこを読んでいるかの印の幅
        const float ScrollSpeed = 700f; // ↑↓を押し続けたときの速さ（画面の点 / 秒）

        /// <summary>1 つの Text に入れてよい字の数の目安。古い Text は 1 字に 4 つの点を使い、6 万 5 千点を超えると描けない。</summary>
        public const int MaxCharsPerText = 12000;

        public RectTransform Root { get; private set; }
        /// <summary>「戻る」（または Esc / B）で閉じたとき。</summary>
        public System.Action Closed;
        public bool Visible => Root != null && Root.gameObject.activeSelf;

        RectTransform viewport, content, barThumb;
        Button backButton;
        float contentHeight;

        /// <summary>いま、どれだけ下まで読み進めたか（画面の点。0 = いちばん上）。</summary>
        public float ScrollY { get; private set; }
        /// <summary>いちばん下まで読んだときの ScrollY。</summary>
        public float MaxScroll => Mathf.Max(0f, contentHeight - ViewHeight);
        float ViewHeight => Height - ViewTop - ViewBottom;

        /// <summary>見せている字を全部つなげたもの（テスト用）。</summary>
        public string AllText
        {
            get
            {
                var sb = new StringBuilder();
                foreach (Text t in content.GetComponentsInChildren<Text>(true)) sb.AppendLine(t.text);
                return sb.ToString();
            }
        }

        public static CreditsPanel Create(RectTransform canvasRoot)
        {
            var p = new CreditsPanel();
            p.Build(canvasRoot);
            p.Root.gameObject.SetActive(false);
            return p;
        }

        /// <summary>ライセンスの全文を読む（無ければ null）。</summary>
        public static string LoadText(Entry e)
        {
            TextAsset asset = Resources.Load<TextAsset>(e.file);
            return asset != null ? asset.text.Replace("\r\n", "\n").TrimEnd() : null;
        }

        void Build(RectTransform canvasRoot)
        {
            Root = MenuKit.CenterPanel(canvasRoot, Width, Height);
            Root.name = "Credits";
            Root.GetComponent<Image>().color = new Color(0.03f, 0.035f, 0.05f, 1f); // 後ろのタイトルの字が透けないよう、透かさない
            Text head = MenuKit.Label(Root, 0, 14, Width, 36, 24, FontStyle.Bold, TextAnchor.MiddleCenter);
            head.text = "クレジット";

            // 読む欄（はみ出した部分は RectMask2D で切って見せない）
            float viewWidth = Width - Pad * 2f;
            viewport = MenuKit.Place(new GameObject("Viewport", typeof(RectTransform)), Root, Pad, ViewTop, viewWidth, ViewHeight);
            viewport.gameObject.AddComponent<RectMask2D>();
            // 透明の板（マウスのホイールを受け取るため）
            var hit = viewport.gameObject.AddComponent<Image>();
            hit.color = new Color(0f, 0f, 0f, 0f);

            content = MenuKit.Place(new GameObject("Content", typeof(RectTransform)), viewport, 0, 0, viewWidth - BarWidth - 14f, 10f);
            contentHeight = FillContent(content.sizeDelta.x);
            content.sizeDelta = new Vector2(content.sizeDelta.x, contentHeight);

            // マウスのホイールで動かす（キーとスティックは Tick で動かす）
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = viewport;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.inertia = false;
            scroll.scrollSensitivity = 40f;
            scroll.onValueChanged.AddListener(_ => { ScrollY = Mathf.Clamp(content.anchoredPosition.y, 0f, MaxScroll); UpdateBar(); });

            // 右の細い印（全体のどのあたりを読んでいるか）
            RectTransform track = MenuKit.Place(new GameObject("Track", typeof(RectTransform)), Root, Width - Pad - BarWidth, ViewTop, BarWidth, ViewHeight);
            track.gameObject.AddComponent<Image>().color = new Color(1f, 1f, 1f, 0.08f);
            barThumb = MenuKit.Place(new GameObject("Thumb", typeof(RectTransform)), track, 0, 0, BarWidth, ViewHeight);
            barThumb.gameObject.AddComponent<Image>().color = new Color(1f, 0.55f, 0.2f, 0.8f); // 差し色の橙

            Text hint = MenuKit.Label(Root, Pad, Height - 58, 420, 40, 12);
            hint.text = "↑↓ / スティックで読み進める（PageUp・PageDown・Home・End も使える）\nEsc / B で戻る";
            hint.color = MenuKit.Grey;
            backButton = MenuKit.Button(Root, Width - Pad - 200f, Height - 60, 200, 44, "戻る", Close, 17);
            backButton.navigation = new Navigation { mode = Navigation.Mode.None }; // ↑↓は読み進めるのに使う
            SetScroll(0f);
        }

        /// <summary>読む欄の中身を、上から順に並べる。返すのは中身の高さ。</summary>
        float FillContent(float width)
        {
            float y = 0f;
            // 古い Text は、空白の無い日本語の長い文を 1 つの語として扱い、変な所で折り返す。1 行に収まる長さで改行しておく
            y = Add(width, y, 14, FontStyle.Normal, MenuKit.Grey, 1.15f,
                "MOCERは、ほかの人が作って配っているものを使わせてもらっています。\nそれぞれのライセンス（使ってよい条件）に従って使っています。");
            y += 10f;

            foreach (Entry e in Entries)
            {
                y = Add(width, y, 18, FontStyle.Bold, Color.white, 1f, e.title);
                y = Add(width, y, 13, FontStyle.Normal, MenuKit.Grey, 1.1f, e.use);
                y = Add(width, y, 14, FontStyle.Normal, new Color(1f, 0.55f, 0.2f), 1f, e.license);
                y = Add(width, y, 13, FontStyle.Normal, Color.white, 1.1f, e.copyright);
                y += 12f;
            }

            y += 6f;
            y = Add(width, y, 18, FontStyle.Bold, new Color(1f, 0.55f, 0.2f), 1f, "ライセンスの全文");
            y += 4f;
            foreach (Entry e in Entries)
            {
                y = Add(width, y, 15, FontStyle.Bold, Color.white, 1f, $"■ {e.title}（{e.license}）");
                string full = LoadText(e) ?? "（ライセンスの全文のファイルが見つかりません）";
                y = Add(width, y, 13, FontStyle.Normal, new Color(0.82f, 0.84f, 0.88f), 1.05f, full);
                y += 16f;
            }
            return y;
        }

        /// <summary>文を 1 つ足す。高さは字の量に合わせ、次の文の位置（y）を返す。</summary>
        float Add(float width, float y, int size, FontStyle style, Color color, float lineSpacing, string body)
        {
            Text t = MenuKit.Label(content, 0, y, width, 10, size, style, TextAnchor.UpperLeft);
            t.lineSpacing = lineSpacing;
            t.color = color;
            t.text = body;
            // 折り返したあとの高さ（幅は上で決めた width）に合わせる
            float h = Mathf.Ceil(t.preferredHeight) + 2f;
            t.rectTransform.sizeDelta = new Vector2(width, h);
            return y + h + 4f;
        }

        public void Show()
        {
            Root.gameObject.SetActive(true);
            SetScroll(0f);
            MenuKit.Select(backButton);
        }

        public void Close()
        {
            if (!Visible) return;
            Root.gameObject.SetActive(false);
            Closed?.Invoke();
        }

        /// <summary>読む位置を決める（0 = いちばん上、MaxScroll = いちばん下）。</summary>
        public void SetScroll(float y)
        {
            ScrollY = Mathf.Clamp(y, 0f, MaxScroll);
            content.anchoredPosition = new Vector2(0f, ScrollY);
            UpdateBar();
        }

        void UpdateBar()
        {
            if (barThumb == null) return;
            float view = ViewHeight;
            float total = Mathf.Max(contentHeight, view);
            float thumb = Mathf.Max(30f, view * view / total);
            float t = MaxScroll > 0f ? ScrollY / MaxScroll : 0f;
            barThumb.sizeDelta = new Vector2(BarWidth, thumb);
            barThumb.anchoredPosition = new Vector2(0f, -(view - thumb) * t);
        }

        /// <summary>毎フレーム呼ぶ（開いているときだけ）。キーとスティックで読み進める。</summary>
        public void Tick(float dt)
        {
            if (!Visible) return;
            Keyboard k = Keyboard.current;
            Gamepad pad = Gamepad.current;
            float dir = 0f;
            if (k != null)
            {
                if (k.downArrowKey.isPressed || k.sKey.isPressed) dir += 1f;
                if (k.upArrowKey.isPressed || k.wKey.isPressed) dir -= 1f;
                if (k.pageDownKey.wasPressedThisFrame) SetScroll(ScrollY + ViewHeight * 0.9f);
                if (k.pageUpKey.wasPressedThisFrame) SetScroll(ScrollY - ViewHeight * 0.9f);
                if (k.endKey.wasPressedThisFrame) SetScroll(MaxScroll);
                if (k.homeKey.wasPressedThisFrame) SetScroll(0f);
            }
            if (pad != null)
            {
                float stick = -pad.leftStick.ReadValue().y;
                if (Mathf.Abs(stick) > 0.2f) dir += stick;
                if (pad.dpad.down.isPressed) dir += 1f;
                if (pad.dpad.up.isPressed) dir -= 1f;
            }
            if (dir != 0f) SetScroll(ScrollY + Mathf.Clamp(dir, -1f, 1f) * ScrollSpeed * dt);
        }
    }
}
