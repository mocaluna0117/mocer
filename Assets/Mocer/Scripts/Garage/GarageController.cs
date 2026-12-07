using System.Collections.Generic;
using Mocer.Hud;
using Mocer.Save;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Mocer.Garage
{
    /// <summary>
    /// ガレージ。車を回転台に載せて見せ、パーツの購入・付け替え、タイヤの購入、セッティング、コースへの出発を行う。
    /// 画面（GarageUI）から呼ばれる。結果はすぐセーブする。
    /// </summary>
    public class GarageController : MonoBehaviour
    {
        [Tooltip("展示する車")]
        public VehicleController car;

        [Tooltip("回転台（車ごと回す）")]
        public Transform turntable;

        [Tooltip("回転の速さ [度/秒]")]
        public float spinSpeed = 10f;

        [Tooltip("最初の車（Kaze 200T）の、パーツを付ける前の性能データ")]
        public CarSpec baseSpec;

        /// <summary>いま乗っている車の、パーツを付ける前の性能データ。</summary>
        public CarSpec BaseSpec
        {
            get
            {
                string id = Profile.currentCar;
                if (string.IsNullOrEmpty(id) || id == CarCatalog.StarterId) return baseSpec;
                if (!baseSpecs.TryGetValue(id, out CarSpec spec) || spec == null) baseSpecs[id] = spec = CarCatalog.Create(id);
                return spec;
            }
        }

        readonly Dictionary<string, CarSpec> baseSpecs = new Dictionary<string, CarSpec>();

        /// <summary>いまの部品・タイヤ・セッティングでの性能。</summary>
        public CarSpec CurrentSpec { get; private set; }

        /// <summary>何かが変わったとき（画面の更新用）。</summary>
        public event System.Action Changed;

        public PlayerProfile Profile => GameProfile.Current;

        /// <summary>行き先のコース（シーン名と表示名）。</summary>
        public static readonly (string scene, string name, string trackId)[] Destinations =
        {
            ("SkidPad", "テスト広場", ""),
            ("Touge", "峠「霧坂」（下り）", Mocer.Tracks.TrackLibrary.TougeId),
            ("Circuit", "サーキット「湾岸」", "circuit_wangan")
        };

        void Start()
        {
            if (car != null)
            {
                // 展示用なので、物理では動かさない
                car.externalStepping = true;
                if (car.Body != null) car.Body.isKinematic = true;
                if (baseSpec == null) baseSpec = car.spec;
            }
            Rebuild();
        }

        void Update()
        {
            if (turntable != null) turntable.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
        }

        /// <summary>性能と、回転台の車の見た目を作り直す（車種・部品・セッティング・色が変わったあと）。</summary>
        public void Rebuild()
        {
            if (baseSpec == null) return;
            CurrentSpec = GarageLogic.BuildSpec(BaseSpec, Profile);
            if (car != null)
            {
                car.spec = CurrentSpec;
                car.Setup();
                if (car.Body != null) car.Body.isKinematic = true;
                if (CarFactory.HasVisuals(car)) CarFactory.RebuildBody(car, GarageLogic.Look(Profile));
            }
            Changed?.Invoke();
        }

        // ---- 操作 ---------------------------------------------------------------

        public PurchaseResult BuyPart(string partId)
        {
            string before = Summary();
            PurchaseResult r = GarageLogic.Buy(Profile, partId, BaseSpec);
            PartDefinition part = PartCatalog.Find(partId);
            if (r == PurchaseResult.Ok)
            {
                GameProfile.Save();
                Rebuild();
                GameMessages.Post($"{part.name}を買って付けました（-¥{part.price:N0}）\n{before} → {Summary()}", new Color(0.5f, 1f, 0.6f), 5f);
            }
            else if (r == PurchaseResult.NotEnoughMoney)
            {
                GameMessages.Post($"お金が足りません（{part.name} ¥{part.price:N0} / 所持金 ¥{Profile.money:N0}）", new Color(1f, 0.5f, 0.4f));
            }
            else if (r == PurchaseResult.NotCompatible)
            {
                GameMessages.Post($"{part.name}は、このクルマには付けられません", new Color(1f, 0.5f, 0.4f));
            }
            return r;
        }

        // ---- 車と見た目 ---------------------------------------------------------

        public PurchaseResult BuyCar(string carId)
        {
            CarModel model = CarCatalog.Find(carId);
            PurchaseResult r = GarageLogic.BuyCar(Profile, carId);
            if (r == PurchaseResult.Ok)
            {
                GameProfile.Save();
                Rebuild();
                GameMessages.Post($"{model.name}を買いました（-¥{model.price:N0}）。いまはこの車に乗っています", new Color(0.5f, 1f, 0.6f), 5f);
            }
            else if (r == PurchaseResult.NotEnoughMoney)
            {
                GameMessages.Post($"お金が足りません（{model.name} ¥{model.price:N0} / 所持金 ¥{Profile.money:N0}）", new Color(1f, 0.5f, 0.4f));
            }
            else if (r == PurchaseResult.NotOnSale)
            {
                GameMessages.Post($"{model.name}は、ストーリーをクリアすると買えます", new Color(1f, 0.5f, 0.4f));
            }
            return r;
        }

        public void SwitchCar(string carId)
        {
            if (GarageLogic.SwitchCar(Profile, carId) != PurchaseResult.Ok) return;
            GameProfile.Save();
            Rebuild();
            GameMessages.Post($"{CarCatalog.Find(carId).name}に乗り換えました", 3f);
        }

        public void Paint(int index)
        {
            PurchaseResult r = GarageLogic.Paint(Profile, index);
            if (r == PurchaseResult.Ok) { GameProfile.Save(); Rebuild(); GameMessages.Post($"ボディを{CarLooks.Paints[index].name}に塗り替えました（-¥{CarLooks.PaintPrice:N0}）", 3f); }
            else if (r == PurchaseResult.NotEnoughMoney) GameMessages.Post("お金が足りません", new Color(1f, 0.5f, 0.4f));
        }

        public void PaintRims(int index)
        {
            PurchaseResult r = GarageLogic.PaintRims(Profile, index);
            if (r == PurchaseResult.Ok) { GameProfile.Save(); Rebuild(); GameMessages.Post($"ホイールを{CarLooks.Rims[index].name}にしました（-¥{CarLooks.RimPrice:N0}）", 3f); }
            else if (r == PurchaseResult.NotEnoughMoney) GameMessages.Post("お金が足りません", new Color(1f, 0.5f, 0.4f));
        }

        public void ChangeWing(int index)
        {
            PurchaseResult r = GarageLogic.ChangeWing(Profile, index);
            if (r == PurchaseResult.Ok) { GameProfile.Save(); Rebuild(); GameMessages.Post($"GTウイングを{CarLooks.WingStyles[index].name}にしました（-¥{CarLooks.WingPrice:N0}）", 3f); }
            else if (r == PurchaseResult.NotEnoughMoney) GameMessages.Post("お金が足りません", new Color(1f, 0.5f, 0.4f));
        }

        public void InstallPart(string partId)
        {
            string before = Summary();
            if (GarageLogic.Install(Profile, partId) != PurchaseResult.Ok) return;
            GameProfile.Save();
            Rebuild();
            GameMessages.Post($"{PartCatalog.Find(partId).name}を付けました\n{before} → {Summary()}", 4f);
        }

        public void Uninstall(PartCategory category)
        {
            string before = Summary();
            GarageLogic.Uninstall(Profile, category);
            GameProfile.Save();
            Rebuild();
            GameMessages.Post($"{PartCatalog.CategoryName(category)}をノーマルに戻しました\n{before} → {Summary()}", 4f);
        }

        public void BuyTires(string compoundId)
        {
            TireCompound c = PartCatalog.FindTire(compoundId);
            if (GarageLogic.BuyTires(Profile, compoundId) == PurchaseResult.Ok)
            {
                GameProfile.Save();
                Rebuild();
                GameMessages.Post($"{c.name}タイヤ（新品）に交換しました（-¥{c.price:N0}）", new Color(0.5f, 1f, 0.6f));
            }
            else
            {
                GameMessages.Post($"お金が足りません（{c.name} ¥{c.price:N0} / 所持金 ¥{Profile.money:N0}）", new Color(1f, 0.5f, 0.4f));
            }
        }

        public void SetTuning(string field, float value)
        {
            if (!GarageLogic.CanTune(Profile, field)) return;
            Profile.tuning.Set(field, value);
            GameProfile.Save();
            Rebuild();
        }

        public void ResetTuning()
        {
            Profile.tuning = TuningSetup.FromSpec(BaseSpec);
            GameProfile.Save();
            Rebuild();
            GameMessages.Post("セッティングを初期値に戻しました", 3f);
        }

        public void Go(string scene)
        {
            if (!Application.CanStreamedLevelBeLoaded(scene))
            {
                GameMessages.Post("そのシーンがありません（メニューの「すべてのシーンを作成」で作れます）", new Color(1f, 0.5f, 0.4f));
                return;
            }
            GameProfile.Save();
            SceneManager.LoadScene(scene);
        }

        /// <summary>サーキットレースへ。level はクラス（0=ルーキー, 1=中級, 2=走り屋）。</summary>
        public void GoRace(int level)
        {
            if (!Application.CanStreamedLevelBeLoaded("CircuitRace"))
            {
                GameMessages.Post("サーキットレースのシーンがありません（メニューの「すべてのシーンを作成」で作れます）", new Color(1f, 0.5f, 0.4f));
                return;
            }
            Profile.raceLevel = level;
            Go("CircuitRace");
        }

        /// <summary>ゼロヨン（ドラッグレース）へ。level は相手の強さ（0=ルーキー, 1=中級, 2=走り屋）。</summary>
        public void GoDrag(int level)
        {
            if (!Application.CanStreamedLevelBeLoaded("DragRace"))
            {
                GameMessages.Post("ゼロヨンのシーンがありません（メニューの「すべてのシーンを作成」で作れます）", new Color(1f, 0.5f, 0.4f));
                return;
            }
            Profile.dragLevel = level;
            Go("DragRace");
        }

        /// <summary>ゼロヨンの勝負の形（1 本勝負 ⇔ 3 本勝負）を切り替える。</summary>
        public void ToggleDragFormat()
        {
            Profile.dragFormat = Profile.dragFormat == 1 ? 0 : 1;
            GameProfile.Save();
            Changed?.Invoke();
        }

        /// <summary>ゼロヨンのスタートの合図（信号の柱 ⇔ 人が振り下ろす）を切り替える。</summary>
        public void ToggleDragSignal()
        {
            Profile.dragSignal = Profile.dragSignal == 1 ? 0 : 1;
            GameProfile.Save();
            Changed?.Invoke();
        }

        /// <summary>ゼロヨンの変速を切り替える（MT ⇔ AT）。ゼロヨンだけの設定で、ほかのコースはいつも AT で始まる。</summary>
        public void ToggleDragShift()
        {
            Profile.dragShift = Profile.dragShift == 1 ? 0 : 1;
            GameProfile.Save();
            Changed?.Invoke();
        }

        /// <summary>峠バトルへ。level は相手の強さ（0=ルーキー, 1=中級, 2=走り屋）。</summary>
        public void GoBattle(int level)
        {
            if (!Application.CanStreamedLevelBeLoaded("TougeBattle"))
            {
                GameMessages.Post("峠バトルのシーンがありません（メニューの「すべてのシーンを作成」で作れます）", new Color(1f, 0.5f, 0.4f));
                return;
            }
            Profile.battleLevel = level;
            Go("TougeBattle");
        }

        // ---- 表示用 -------------------------------------------------------------

        /// <summary>性能の要約（「250PS / 1310kg」）。</summary>
        public string Summary()
        {
            if (CurrentSpec == null) return "";
            return $"{CarStats.PeakPower(CurrentSpec, out _):0}PS / {CurrentSpec.body.mass:0}kg";
        }

        /// <summary>タイヤの残り（4本で一番減っているもの）0〜1。</summary>
        public float TireRemaining()
        {
            List<TireState> tires = Profile.tires;
            if (tires == null || tires.Count != 4) return 1f;
            float worst = 0f;
            foreach (TireState t in tires) worst = Mathf.Max(worst, t.wear);
            return 1f - worst;
        }
    }
}
