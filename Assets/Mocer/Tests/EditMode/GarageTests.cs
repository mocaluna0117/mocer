using System.Collections.Generic;
using NUnit.Framework;
using Mocer.Garage;
using Mocer.Save;
using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.Tests
{
    /// <summary>ガレージ（パーツ・タイヤ・セッティング・買い物）の計算テスト。</summary>
    public class GarageTests
    {
        CarSpec stock;

        [SetUp]
        public void SetUp() { stock = CarSpecFactory.CreateFRTurboCoupe(); }

        [TearDown]
        public void TearDown() { Object.DestroyImmediate(stock); }

        CarSpec Build(params string[] partIds)
        {
            var parts = new List<PartDefinition>();
            foreach (string id in partIds) parts.Add(PartCatalog.Find(id));
            return CarBuild.Build(stock, parts, PartCatalog.DefaultTire, new TuningSetup());
        }

        [Test]
        public void パーツの一覧_名前が重ならず_レベルが上がるほど高い()
        {
            var ids = new HashSet<string>();
            foreach (PartDefinition p in PartCatalog.Parts) Assert.IsTrue(ids.Add(p.id), p.id);
            foreach (PartCategory c in System.Enum.GetValues(typeof(PartCategory)))
            {
                List<PartDefinition> list = PartCatalog.InCategory(c);
                Assert.IsNotEmpty(list, c.ToString());
                for (int i = 1; i < list.Count; i++)
                {
                    Assert.Greater(list[i].level, list[i - 1].level);
                    Assert.Greater(list[i].price, list[i - 1].price);
                }
            }
        }

        [Test]
        public void ノーマルの車は約250馬力_パーツなしなら性能は変わらない()
        {
            CarSpec built = Build();
            float power = CarStats.PeakPower(built, out float rpm);
            Debug.Log($"[GARAGE] ノーマル: {power:0}PS @{rpm:0}rpm {CarStats.PeakTorque(built):0}N·m {built.body.mass:0}kg");
            Assert.That(power, Is.InRange(235f, 265f));
            Assert.AreEqual(stock.body.mass, built.body.mass);
            Assert.AreEqual(stock.engine.torqueCurve.Evaluate(5000f), built.engine.torqueCurve.Evaluate(5000f), 0.01f);
            Assert.AreNotSame(stock, built, "元のデータは書き換えない（複製を作る）");
            Object.DestroyImmediate(built);
        }

        [Test]
        public void エンジンとタービンで馬力が上がり_大型タービンは高回転ほど伸びる()
        {
            CarSpec engine = Build("engine3");
            CarSpec turbo = Build("turbo3");
            CarSpec both = Build("engine3", "turbo3");
            float p0 = CarStats.PeakPower(stock, out _), pe = CarStats.PeakPower(engine, out _), pt = CarStats.PeakPower(turbo, out _), pb = CarStats.PeakPower(both, out _);
            Debug.Log($"[GARAGE] 馬力: ノーマル{p0:0} エンジンLv3 {pe:0} タービンLv3 {pt:0} 両方{pb:0}PS");
            Assert.AreEqual(p0 * 1.2f, pe, p0 * 0.05f, "エンジンLv3は約2割増し");
            Assert.Greater(engine.engine.redlineRpm, stock.engine.redlineRpm + 500f);
            float lowGain = turbo.engine.torqueCurve.Evaluate(2500f) / stock.engine.torqueCurve.Evaluate(2500f);
            float highGain = turbo.engine.torqueCurve.Evaluate(6000f) / stock.engine.torqueCurve.Evaluate(6000f);
            Assert.Less(lowGain, 1.05f, "大型タービンは低回転ではほとんど変わらない");
            Assert.Greater(highGain, 1.3f, "高回転で大きく伸びる");
            Assert.Greater(turbo.engine.turboLag, stock.engine.turboLag, "ターボラグが増える");
            Assert.That(pb, Is.InRange(330f, 450f));
            Assert.GreaterOrEqual(both.gearbox.clutchMaxTorque, CarStats.PeakTorque(both) * 1.6f, "クラッチが滑らない容量になる");
        }

        [Test]
        public void 軽量化_切れ角_LSD_ブレーキ_エアロが反映される()
        {
            CarSpec s = Build("weight3", "steer2", "lsd2", "brake2", "aero2", "susp2");
            Assert.AreEqual(stock.body.mass - 140f, s.body.mass, 0.01f);
            Assert.Less(s.body.inertia.y, stock.body.inertia.y, "軽くなると回りやすくなる");
            Assert.AreEqual(58f, s.steering.maxAngleDeg);
            Assert.AreEqual(0.7f, s.differential.lockCoast, 1e-4f);
            Assert.AreEqual(stock.brakes.maxTorque * 1.35f, s.brakes.maxTorque, 1f);
            Assert.Greater(s.aero.downforceRear, stock.aero.downforceRear + 0.3f);
            Assert.AreEqual(stock.front.springRate * 1.6f, s.front.springRate, 1f);
            Assert.Less(s.body.comHeight, stock.body.comHeight - 0.05f, "軽量化と車高調で重心が下がる");
        }

        [Test]
        public void タイヤの種類でグリップと減り方が変わる()
        {
            CarSpec semi = CarBuild.Build(stock, new List<PartDefinition>(), PartCatalog.FindTire("semislick"), new TuningSetup());
            CarSpec drift = CarBuild.Build(stock, new List<PartDefinition>(), PartCatalog.FindTire("drift"), new TuningSetup());
            Assert.AreEqual(stock.rear.tire.peakFrictionLat * 1.16f, semi.rear.tire.peakFrictionLat, 1e-4f);
            Assert.Less(semi.rear.tire.wearEnergy, stock.rear.tire.wearEnergy, "セミスリックはよく減る");
            Assert.Greater(drift.rear.tire.wearEnergy, stock.rear.tire.wearEnergy, "ドリフト用は長持ち");
            Assert.Greater(drift.rear.tire.slideGripRatio, stock.rear.tire.slideGripRatio, "ドリフト用は滑ってもグリップが残る");
            Assert.Less(semi.rear.tire.wetGripFactor, stock.rear.tire.wetGripFactor, "セミスリックは雨に弱い");
        }

        [Test]
        public void セッティング_車高調が無いとバネは変えられず_付ければ反映される()
        {
            var tuning = new TuningSetup { springRear = 1.4f, finalDrive = 4.5f, brakeBias = 0.7f };
            CarSpec without = CarBuild.Build(stock, new List<PartDefinition>(), null, tuning);
            CarSpec with = CarBuild.Build(stock, new List<PartDefinition> { PartCatalog.Find("susp1") }, null, tuning);
            Assert.AreEqual(stock.rear.springRate, without.rear.springRate, 1f, "車高調が無ければバネは変わらない");
            Assert.AreEqual(4.5f, without.gearbox.finalDrive, 1e-4f, "ギア比はいつでも変えられる");
            Assert.AreEqual(0.7f, without.brakes.frontBias, 1e-4f);
            Assert.AreEqual(stock.rear.springRate * 1.3f * 1.4f, with.rear.springRate, 1f, "車高調の分とセッティングの分が両方効く");

            tuning.Set("springFront", 9f);
            Assert.AreEqual(1.5f, tuning.springFront, "範囲の外の値は、範囲の端に収める");
            var profile = new PlayerProfile();
            Assert.IsTrue(GarageLogic.CanTune(profile, "finalDrive"));
            Assert.IsFalse(GarageLogic.CanTune(profile, "springFront"));
            Assert.IsFalse(GarageLogic.CanTune(profile, "lsdLockPower"));
        }

        [Test]
        public void 発進の回転は_パーツなしで決められ_0なら使わない()
        {
            var tuning = new TuningSetup();
            Assert.AreEqual(0f, tuning.launchRpm, "はじめは使わない（これまでどおり回転の上限まで回る）");
            Assert.IsTrue(GarageLogic.CanTune(new PlayerProfile(), "launchRpm"), "パーツなしで決められる");

            tuning.Set("launchRpm", 4537f);
            Assert.AreEqual(4500f, tuning.launchRpm, "100rpm 刻みにそろえる");
            tuning.Set("launchRpm", 500f);
            Assert.AreEqual(TuningSetup.LaunchRpmMin, tuning.launchRpm, "低すぎる値は下の端に収める");
            tuning.Set("launchRpm", 0f);
            Assert.AreEqual(0f, tuning.launchRpm, "0（使わない）に戻せる");

            tuning.Set("launchRpm", 4500f);
            CarSpec built = CarBuild.Build(stock, new List<PartDefinition>(), null, tuning);
            Assert.AreEqual(4500f, built.engine.launchControlRpm, 1e-3f, "セッティングの値がエンジンに入る");
            Assert.AreEqual(0f, stock.engine.launchControlRpm, "元の車のデータは変えない");

            // 発進の回転が入る前のセーブ（項目が無い）は、使わない扱いで読み込まれる
            string json = "{\"version\":2,\"money\":1000,\"tuning\":{\"finalDrive\":4.3,\"brakeBias\":0.64}}";
            string path = System.IO.Path.Combine(Application.temporaryCachePath, "old_save_launch.json");
            System.IO.File.WriteAllText(path, json);
            PlayerProfile p = SaveSystem.Load(path);
            System.IO.File.Delete(path);
            Assert.AreEqual(0f, p.tuning.launchRpm);
        }

        [Test]
        public void 買い物_お金があれば買えて自動で付き_同じ種類は付け替わる()
        {
            var profile = new PlayerProfile { money = 100000 };
            Assert.AreEqual(PurchaseResult.Ok, GarageLogic.Buy(profile, "engine1"));
            Assert.AreEqual(100000 - 25000, profile.money);
            Assert.IsTrue(GarageLogic.IsInstalled(profile, "engine1"));
            Assert.AreEqual(PurchaseResult.AlreadyOwned, GarageLogic.Buy(profile, "engine1"));
            Assert.AreEqual(PurchaseResult.Ok, GarageLogic.Buy(profile, "engine2"));
            Assert.IsFalse(GarageLogic.IsInstalled(profile, "engine1"), "同じ種類は1つだけ");
            Assert.IsTrue(GarageLogic.IsInstalled(profile, "engine2"));
            Assert.AreEqual(PurchaseResult.Ok, GarageLogic.Install(profile, "engine1"), "持っていれば付け直せる（無料）");
            Assert.AreEqual(15000, profile.money);
            Assert.AreEqual(PurchaseResult.NotEnoughMoney, GarageLogic.Buy(profile, "turbo3"));
            Assert.AreEqual(15000, profile.money);
            Assert.AreEqual(PurchaseResult.NotOwned, GarageLogic.Install(profile, "turbo3"));
            GarageLogic.Uninstall(profile, PartCategory.Engine);
            Assert.IsFalse(GarageLogic.HasCategory(profile, PartCategory.Engine));
            Assert.AreEqual(2, profile.ownedParts.Count, "外しても持ったまま");
        }

        [Test]
        public void ガレージより前の古いセーブを読んでも_新しい項目は初期値になる()
        {
            // M5 までのセーブ（パーツ・タイヤの種類・セッティング・ドリフト補助の項目がない）
            string json = "{\"version\":1,\"money\":87000,\"totalEarned\":57000,\"records\":[{\"eventId\":\"touge_kirizaka_ta\",\"bestTime\":76.8,\"bestScore\":-1,\"bestRank\":\"A\",\"runs\":2}]," +
                          "\"tires\":[{\"wear\":0.1,\"temperature\":51},{\"wear\":0.09,\"temperature\":50},{\"wear\":0.19,\"temperature\":69},{\"wear\":0.19,\"temperature\":67}],\"keyboardLayout\":\"\"}";
            string path = System.IO.Path.Combine(Application.temporaryCachePath, "old_save_test.json");
            System.IO.File.WriteAllText(path, json);
            PlayerProfile p = SaveSystem.Load(path);
            System.IO.File.Delete(path);

            Assert.AreEqual(87000, p.money, "お金は引き継ぐ");
            Assert.AreEqual(4, p.tires.Count, "タイヤの減り具合も引き継ぐ");
            Assert.IsTrue(p.driftAssist, "ドリフト補助は入");
            Assert.AreEqual("sport", p.tireCompound);
            Assert.IsNotNull(p.tuning);
            Assert.AreEqual(4.083f, p.tuning.finalDrive, 1e-4f, "セッティングは初期値（0 にならない）");
            Assert.AreEqual(1f, p.tuning.springRear, 1e-4f);
            Assert.AreEqual(0.64f, p.tuning.brakeBias, 1e-4f);
            Assert.IsNotNull(p.ownedParts);
            Assert.IsEmpty(p.installedParts);
        }

        // ---- 車種（M9） ---------------------------------------------------------------

        [Test]
        public void どの車種も_パーツなしなら素の性能のまま_セッティングもその車の値()
        {
            foreach (CarModel model in CarCatalog.Models)
            {
                CarSpec baseSpec = model.create();
                CarSpec built = CarBuild.Build(baseSpec, new List<PartDefinition>(), PartCatalog.DefaultTire, TuningSetup.FromSpec(baseSpec));
                float power = CarStats.PeakPower(built, out _);
                Debug.Log($"[GARAGE] {model.name}: {built.drivetrain.LayoutName} {power:0}PS {built.body.mass:0}kg ¥{model.price:N0}");
                Assert.AreEqual(baseSpec.gearbox.finalDrive, built.gearbox.finalDrive, 1e-5f, model.name + " ファイナル");
                Assert.AreEqual(baseSpec.front.camberDeg, built.front.camberDeg, 1e-5f, model.name + " キャンバー前");
                Assert.AreEqual(baseSpec.rear.camberDeg, built.rear.camberDeg, 1e-5f, model.name + " キャンバー後");
                Assert.AreEqual(baseSpec.brakes.frontBias, built.brakes.frontBias, 1e-5f, model.name + " ブレーキ配分");
                Assert.AreEqual(baseSpec.body.mass, built.body.mass, 1e-3f);
                Assert.AreEqual(baseSpec.drivetrain.layout, built.drivetrain.layout);
                Assert.AreEqual(baseSpec.rear.tire.peakFrictionLat, built.rear.tire.peakFrictionLat, 1e-5f);
                Assert.AreEqual(CarStats.PeakPower(baseSpec, out _), power, 0.5f);
                Object.DestroyImmediate(built);
                Object.DestroyImmediate(baseSpec);
            }
        }

        [Test]
        public void ターボでない車にタービンは付かず_FFのLSDは前輪のデフに効く()
        {
            // 2026-12-08 から最初の 6 台はみな FR（いまは FF の車が無い）。FF の車を増やしたときのために、ハッチバックを FF にして確かめる
            CarSpec ff = CarSpecFactory.CreateFFHatch();
            ff.drivetrain = new DrivetrainSpec { layout = DriveLayout.FrontWheelDrive, engine = EnginePosition.Front };
            var profile = new PlayerProfile { money = 999999 };
            Assert.AreEqual(PurchaseResult.NotCompatible, GarageLogic.Buy(profile, "turbo1", ff), "NAエンジンにタービンは付けられない");
            Assert.AreEqual(999999, profile.money, "お金は減らない");
            CarSpec withTurbo = CarBuild.Build(ff, new List<PartDefinition> { PartCatalog.Find("turbo3") }, null, TuningSetup.FromSpec(ff));
            Assert.AreEqual(CarStats.PeakPower(ff, out _), CarStats.PeakPower(withTurbo, out _), 0.5f, "（万一付いていても）性能は変わらない");

            CarSpec lsd = CarBuild.Build(ff, new List<PartDefinition> { PartCatalog.Find("lsd2") }, null, TuningSetup.FromSpec(ff));
            Assert.AreEqual(0.75f, lsd.drivetrain.frontDifferential.lockPower, 1e-5f, "FFのLSDは前輪のデフに効く");
            Assert.AreEqual(ff.differential.lockPower, lsd.differential.lockPower, 1e-5f, "後輪のデフはそのまま");
            foreach (var o in new Object[] { ff, withTurbo, lsd }) Object.DestroyImmediate(o);
        }

        [Test]
        public void 車を買って乗り換えても_それぞれの車のパーツやセッティングや色は残る()
        {
            var profile = new PlayerProfile { money = 200000 };
            GarageLogic.Buy(profile, "engine1");
            profile.tuning.springRear = 1.3f;
            profile.tires.Add(new TireState { wear = 0.4f });
            profile.paint = 2;
            Assert.AreEqual(PurchaseResult.Ok, GarageLogic.BuyCar(profile, "kogarashi"));
            Assert.AreEqual(200000 - 25000 - CarCatalog.Find("kogarashi").price, profile.money);
            Assert.AreEqual("kogarashi", profile.currentCar, "買った車に乗っている");
            Assert.IsEmpty(profile.installedParts, "新しい車にはパーツが無い");
            Assert.AreEqual(CarSpecFactory.CreateFRRoadster().gearbox.finalDrive, profile.tuning.finalDrive, 1e-4f, "セッティングはその車の値から");
            Assert.AreEqual(CarCatalog.Find("kogarashi").defaultPaint, profile.paint);
            GarageLogic.Buy(profile, "weight1");
            GarageLogic.Paint(profile, 4);

            Assert.AreEqual(PurchaseResult.Ok, GarageLogic.SwitchCar(profile, CarCatalog.StarterId));
            CollectionAssert.AreEqual(new[] { "engine1" }, profile.installedParts, "Kaze のパーツが戻る");
            Assert.AreEqual(1.3f, profile.tuning.springRear, 1e-5f);
            Assert.AreEqual(0.4f, profile.tires[0].wear, 1e-5f, "タイヤの減り具合も戻る");
            Assert.AreEqual(2, profile.paint);

            Assert.AreEqual(PurchaseResult.Ok, GarageLogic.SwitchCar(profile, "kogarashi"));
            CollectionAssert.AreEqual(new[] { "weight1" }, profile.installedParts);
            Assert.AreEqual(4, profile.paint);
            Assert.AreEqual(PurchaseResult.AlreadyOwned, GarageLogic.BuyCar(profile, "kogarashi"));
            Assert.AreEqual(PurchaseResult.NotOwned, GarageLogic.SwitchCar(profile, "oboro"));
            CollectionAssert.AreEquivalent(new[] { "kogarashi", CarCatalog.StarterId }, GarageLogic.OwnedCars(profile));
        }

        [Test]
        public void 御堂の車はストーリーをクリアするまで売っておらず_クリアしたら買える()
        {
            // ユーザー: 「プレイヤーはクリア後に変えるようになる感じにしたい」（2026-12-07）
            var profile = new PlayerProfile { money = 999999 };
            CarModel yogiri = CarCatalog.Models.Find(m => m.id == "yogiri");
            Assert.IsNotNull(yogiri, "御堂の車（Yogiri 280R）が車の一覧にある");
            Assert.IsTrue(yogiri.afterStoryClear);
            Assert.IsFalse(GarageLogic.OnSale(profile, yogiri), "クリアするまでは売っていない");
            Assert.AreEqual(PurchaseResult.NotOnSale, GarageLogic.BuyCar(profile, "yogiri"));
            Assert.AreEqual(999999, profile.money, "お金は減らない");
            Assert.IsFalse(GarageLogic.OwnsCar(profile, "yogiri"));

            profile.story.cleared = true;
            Assert.IsTrue(GarageLogic.OnSale(profile, yogiri), "クリアしたら売っている");
            Assert.AreEqual(PurchaseResult.Ok, GarageLogic.BuyCar(profile, "yogiri"));
            Assert.AreEqual("yogiri", profile.currentCar);
            Assert.AreEqual(999999 - yogiri.price, profile.money);

            // ほかの車は、クリアしなくても売っている
            foreach (CarModel m in CarCatalog.Models)
                if (m.id != "yogiri") Assert.IsTrue(GarageLogic.OnSale(new PlayerProfile(), m), m.name);
            // 古いセーブ（cleared の項目が無い）は、クリアしていない扱い
            Assert.IsFalse(JsonUtility.FromJson<PlayerProfile>("{\"money\":5000,\"story\":{\"started\":true}}").story.cleared);
        }

        [Test]
        public void 車種が増える前のセーブは_最初の車のデータとして読み込まれる()
        {
            string json = "{\"version\":1,\"money\":87000,\"ownedParts\":[\"engine1\"],\"installedParts\":[\"engine1\"],\"tireCompound\":\"drift\"," +
                          "\"tuning\":{\"finalDrive\":4.3,\"camberFront\":-2.0,\"camberRear\":-1.0,\"brakeBias\":0.64,\"rideHeight\":0,\"springFront\":1,\"springRear\":1.2,\"damperFront\":1,\"damperRear\":1,\"antiRollFront\":1,\"antiRollRear\":1,\"lsdLockPower\":-1,\"lsdLockCoast\":-1,\"lsdPreload\":-1}}";
            string path = System.IO.Path.Combine(Application.temporaryCachePath, "old_save_m8.json");
            System.IO.File.WriteAllText(path, json);
            PlayerProfile p = SaveSystem.Load(path);
            System.IO.File.Delete(path);
            Assert.AreEqual(CarCatalog.StarterId, p.currentCar);
            Assert.IsNotNull(p.storedCars);
            Assert.IsEmpty(p.storedCars);
            CollectionAssert.AreEqual(new[] { "engine1" }, p.installedParts);
            Assert.AreEqual("drift", p.tireCompound);
            Assert.AreEqual(4.3f, p.tuning.finalDrive, 1e-4f);
            Assert.AreEqual(0, p.paint, "色は最初の赤");
        }

        [Test]
        public void 塗り替えは有料で_同じ色ならお金はかからない()
        {
            var profile = new PlayerProfile { money = 5000 };
            Assert.AreEqual(PurchaseResult.AlreadyOwned, GarageLogic.Paint(profile, 0));
            Assert.AreEqual(5000, profile.money);
            Assert.AreEqual(PurchaseResult.Ok, GarageLogic.Paint(profile, 3));
            Assert.AreEqual(5000 - CarLooks.PaintPrice, profile.money);
            Assert.AreEqual(PurchaseResult.Ok, GarageLogic.PaintRims(profile, 2));
            Assert.AreEqual(PurchaseResult.NotEnoughMoney, GarageLogic.Paint(profile, 5));
            Assert.AreEqual(2, GarageLogic.Look(profile).rim == CarLooks.Rim(2) ? 2 : -1);
            profile.ownedParts.Add("aero2"); profile.installedParts.Add("aero2");
            Assert.AreEqual(2, GarageLogic.Look(profile).wing, "エアロLv2でGTウイング");
        }

        [Test]
        public void GTウイングの形は_フルエアロのときだけ有料で替えられ_走りは変わらない()
        {
            var profile = new PlayerProfile { money = 100000 };
            Assert.AreEqual(PurchaseResult.NotCompatible, GarageLogic.ChangeWing(profile, 2), "エアロなしでは替えられない");
            profile.ownedParts.Add("aero1"); profile.installedParts.Add("aero1");
            Assert.AreEqual(PurchaseResult.NotCompatible, GarageLogic.ChangeWing(profile, 2), "リアウイング（Lv1）でも替えられない");
            profile.ownedParts.Add("aero2");
            Assert.AreEqual(PurchaseResult.Ok, GarageLogic.Install(profile, "aero2"), "フルエアロに付け替える（リアウイングは外れる）");
            Assert.AreEqual(2, GarageLogic.WingLevel(profile));

            CarSpec before = GarageLogic.BuildSpec(stock, profile);
            Assert.AreEqual(PurchaseResult.AlreadyOwned, GarageLogic.ChangeWing(profile, 0), "いまの形ならお金はかからない");
            Assert.AreEqual(100000, profile.money);
            Assert.AreEqual(PurchaseResult.Ok, GarageLogic.ChangeWing(profile, 3));
            Assert.AreEqual(100000 - CarLooks.WingPrice, profile.money);
            Assert.AreEqual(3, GarageLogic.Look(profile).wingStyle);
            Assert.AreEqual(PurchaseResult.Unknown, GarageLogic.ChangeWing(profile, CarLooks.WingStyles.Length));
            CarSpec after = GarageLogic.BuildSpec(stock, profile);
            Assert.AreEqual(JsonUtility.ToJson(before), JsonUtility.ToJson(after), "形を替えても性能データは同じ");
            Object.DestroyImmediate(before);
            Object.DestroyImmediate(after);

            // 乗り換えても、その車の形を覚えている
            profile.storedCars.Add(new StoredCar { carId = "hibari" });
            Assert.AreEqual(PurchaseResult.Ok, GarageLogic.SwitchCar(profile, "hibari"));
            Assert.AreEqual(0, profile.wingStyle, "ほかの車は最初の形");
            Assert.AreEqual(PurchaseResult.Ok, GarageLogic.SwitchCar(profile, CarCatalog.StarterId));
            Assert.AreEqual(3, profile.wingStyle, "戻ると前の形");

            // 前のセーブ（形の項目が無い）は、最初の形（図の GT ウイング）で読める
            PlayerProfile old = JsonUtility.FromJson<PlayerProfile>("{\"version\":1,\"money\":500,\"paint\":2}");
            Assert.AreEqual(0, old.wingStyle);
            Assert.AreEqual(0, GarageLogic.Look(old).wingStyle);
        }

        [Test]
        public void タイヤを買うと新品になり_種類も変えられる()
        {
            var profile = new PlayerProfile { money = 60000 };
            for (int i = 0; i < 4; i++) profile.tires.Add(new TireState { wear = 0.8f, temperature = 60f });
            Assert.AreEqual(PurchaseResult.Ok, GarageLogic.BuyTires(profile, "semislick"));
            Assert.AreEqual(5000, profile.money);
            Assert.AreEqual("semislick", profile.tireCompound);
            foreach (TireState t in profile.tires) Assert.AreEqual(0f, t.wear);
            Assert.AreEqual(PurchaseResult.NotEnoughMoney, GarageLogic.BuyTires(profile, "sport"));
        }
    }
}
