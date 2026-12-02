using Mocer.Garage;
using Mocer.Save;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Mocer.Hud
{
    /// <summary>
    /// タイトル画面。いま乗っている車を回転台に飾り、メニューを出す。
    ///   はじめる（ガレージへ） / 設定 / 終了
    /// </summary>
    public class TitleMenu : MonoBehaviour
    {
        [Tooltip("飾る車（展示用。物理では動かさない）")]
        public VehicleController car;
        [Tooltip("車を載せて回す台")]
        public Transform turntable;
        public float spinSpeed = 12f;

        Canvas canvas;
        RectTransform root, menu;
        SettingsPanel settings;
        Button startButton, settingsButton, quitButton;

        public Canvas Canvas => canvas;
        public SettingsPanel Settings => settings;

        void Start()
        {
            MenuKit.EnsureEventSystem();
            MenuKit.ApplyVolume();
            ShowPlayerCar();
            Build();
            MenuKit.Select(startButton);
        }

        void ShowPlayerCar()
        {
            if (car == null) return;
            PlayerProfile profile = GameProfile.Current;
            car.externalStepping = true;
            car.spec = GarageLogic.BuildSpec(CarCatalog.Create(profile.currentCar), profile);
            car.Setup();
            if (car.Body != null) car.Body.isKinematic = true;
            if (CarFactory.HasVisuals(car)) CarFactory.RebuildBody(car, GarageLogic.Look(profile));
        }

        void Build()
        {
            root = MenuKit.CreateCanvas(transform, "TitleCanvas", 50, out canvas);

            // タイトル（左上）
            RectTransform titleBox = MenuKit.Place(new GameObject("Title", typeof(RectTransform)), root, 60, 70, 700, 160);
            Text title = MenuKit.Label(titleBox, 0, 0, 700, 90, 72, FontStyle.Bold);
            title.text = "MOCER";
            title.color = Color.white;
            var shadow = title.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.6f);
            shadow.effectDistance = new Vector2(3f, -3f);
            Text sub = MenuKit.Label(titleBox, 6, 92, 700, 30, 20, FontStyle.Bold);
            sub.text = "峠ドリフト ・ 峠バトル ・ サーキットレース";
            sub.color = new Color(1f, 0.55f, 0.45f);

            // メニュー（左下）
            menu = MenuKit.Place(new GameObject("Menu", typeof(RectTransform)), root, 60, 300, 340, 330);
            menu.gameObject.AddComponent<Image>().color = MenuKit.PanelColor;
            startButton = MenuKit.Button(menu, 30, 30, 280, 56, "はじめる", StartGame, 22);
            settingsButton = MenuKit.Button(menu, 30, 100, 280, 48, "設定", OpenSettings, 18);
            quitButton = MenuKit.Button(menu, 30, 162, 280, 48, "終了", Quit, 18);
            MenuKit.LinkVertical(startButton, settingsButton, quitButton);

            PlayerProfile profile = GameProfile.Current;
            Text info = MenuKit.Label(menu, 30, 222, 280, 50, 14);
            info.text = $"所持金 ¥{profile.money:N0}\nいまの車  {CarCatalog.Find(profile.currentCar).name}";
            info.color = MenuKit.Grey;
            Text hint = MenuKit.Label(menu, 30, 282, 280, 36, 12);
            hint.text = "↑↓ / 十字キーで選んで、Enter / A で決定";
            hint.color = MenuKit.Grey;

            settings = SettingsPanel.Create(root);
            settings.Closed = () => { menu.gameObject.SetActive(true); MenuKit.Select(settingsButton); };
        }

        void Update()
        {
            if (turntable != null) turntable.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
            if (settings == null || !settings.Visible) return;
            Keyboard keys = Keyboard.current;
            Gamepad pad = Gamepad.current;
            if ((keys != null && keys.escapeKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame))
                settings.Close();
        }

        public void StartGame()
        {
            if (!Application.CanStreamedLevelBeLoaded("Garage"))
            {
                GameMessages.Post("ガレージのシーンがありません（メニューの「すべてのシーンを作成」で作れます）", new Color(1f, 0.5f, 0.4f));
                return;
            }
            SceneManager.LoadScene("Garage");
        }

        void OpenSettings()
        {
            menu.gameObject.SetActive(false);
            settings.Show();
        }

        void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
