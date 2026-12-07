using System.Collections.Generic;
using Mocer.Save;
using Mocer.Vehicle;

namespace Mocer.Garage
{
    /// <summary>買い物の結果。NotOnSale = まだ売っていない（ストーリーをクリアしたら買える車。2026-12-07）</summary>
    public enum PurchaseResult { Ok, AlreadyOwned, NotEnoughMoney, NotOwned, Unknown, NotCompatible, NotOnSale }

    /// <summary>
    /// ガレージでの買い物と付け替え（画面は扱わない）。セーブデータ（PlayerProfile）だけを書き換える。
    /// MonoBehaviour ではないので、テストから直接使える。
    /// </summary>
    public static class GarageLogic
    {
        /// <summary>パーツを買う（買ったら自動で付ける）。baseSpec を渡すと、その車に付けられるかも確かめる。</summary>
        public static PurchaseResult Buy(PlayerProfile profile, string partId, CarSpec baseSpec = null)
        {
            PartDefinition part = PartCatalog.Find(partId);
            if (part == null) return PurchaseResult.Unknown;
            if (baseSpec != null && !CarBuild.Fits(part, baseSpec)) return PurchaseResult.NotCompatible;
            if (profile.ownedParts.Contains(partId)) return PurchaseResult.AlreadyOwned;
            if (!profile.TrySpend(part.price)) return PurchaseResult.NotEnoughMoney;
            profile.ownedParts.Add(partId);
            Install(profile, partId);
            return PurchaseResult.Ok;
        }

        /// <summary>持っているパーツを付ける（同じ種類のパーツは外れる）。</summary>
        public static PurchaseResult Install(PlayerProfile profile, string partId)
        {
            PartDefinition part = PartCatalog.Find(partId);
            if (part == null) return PurchaseResult.Unknown;
            if (!profile.ownedParts.Contains(partId)) return PurchaseResult.NotOwned;
            profile.installedParts.RemoveAll(id => PartCatalog.Find(id)?.category == part.category);
            profile.installedParts.Add(partId);
            return PurchaseResult.Ok;
        }

        /// <summary>その種類のパーツを外して、元に戻す。</summary>
        public static void Uninstall(PlayerProfile profile, PartCategory category)
        {
            profile.installedParts.RemoveAll(id => PartCatalog.Find(id)?.category == category);
        }

        public static bool IsInstalled(PlayerProfile profile, string partId) => profile.installedParts.Contains(partId);

        public static bool HasCategory(PlayerProfile profile, PartCategory category)
        {
            foreach (string id in profile.installedParts)
                if (PartCatalog.Find(id)?.category == category) return true;
            return false;
        }

        /// <summary>付けているパーツの一覧。</summary>
        public static List<PartDefinition> InstalledParts(PlayerProfile profile)
        {
            var list = new List<PartDefinition>();
            foreach (string id in profile.installedParts)
            {
                PartDefinition p = PartCatalog.Find(id);
                if (p != null) list.Add(p);
            }
            return list;
        }

        /// <summary>
        /// タイヤを買う（新品の4本に交換）。違う種類を選べば、その種類に履き替える。
        /// 交換したタイヤは新品になるので、セーブデータのタイヤの摩耗も0に戻す。
        /// </summary>
        public static PurchaseResult BuyTires(PlayerProfile profile, string compoundId)
        {
            TireCompound c = PartCatalog.FindTire(compoundId);
            if (!profile.TrySpend(c.price)) return PurchaseResult.NotEnoughMoney;
            profile.tireCompound = c.id;
            profile.tires.Clear();
            for (int i = 0; i < 4; i++) profile.tires.Add(new TireState { wear = 0f, temperature = 0f });
            return PurchaseResult.Ok;
        }

        /// <summary>いまの部品・タイヤ・セッティングで作った性能データ。</summary>
        public static CarSpec BuildSpec(CarSpec baseSpec, PlayerProfile profile)
        {
            return CarBuild.Build(baseSpec, InstalledParts(profile), PartCatalog.FindTire(profile.tireCompound), profile.tuning);
        }

        // ---- 見た目 ----------------------------------------------------------------

        /// <summary>いま乗っている車の見た目（色と、エアロパーツで決まるリアウイングと、GT ウイングの形）。</summary>
        public static CarLook Look(PlayerProfile profile)
        {
            return new CarLook
            {
                paint = CarLooks.Paint(profile.paint),
                rim = CarLooks.Rim(profile.rim),
                wing = WingLevel(profile),
                wingStyle = CarLooks.ClampWingStyle(profile.wingStyle)
            };
        }

        /// <summary>リアウイングの段階（付けているエアロパーツのレベル。0 = エアロなし）。</summary>
        public static int WingLevel(PlayerProfile profile)
        {
            int wing = 0;
            foreach (PartDefinition p in InstalledParts(profile))
                if (p.category == PartCategory.Aero) wing = UnityEngine.Mathf.Max(wing, p.level);
            return wing;
        }

        /// <summary>
        /// GT ウイングの形を替える（見た目だけ。走りは変わらない）。エアロの「フルエアロ」（レベル 2）を付けているときだけ替えられる。
        /// 3D モデルの無い車では見た目が変わらないので、ガレージの画面はボタンを出さない（GarageUI）。
        /// </summary>
        public static PurchaseResult ChangeWing(PlayerProfile profile, int index)
        {
            if (index < 0 || index >= CarLooks.WingStyles.Length) return PurchaseResult.Unknown;
            if (WingLevel(profile) < 2) return PurchaseResult.NotCompatible;
            if (profile.wingStyle == index) return PurchaseResult.AlreadyOwned;
            if (!profile.TrySpend(CarLooks.WingPrice)) return PurchaseResult.NotEnoughMoney;
            profile.wingStyle = index;
            return PurchaseResult.Ok;
        }

        /// <summary>ボディを塗り替える（同じ色なら何もしない）。</summary>
        public static PurchaseResult Paint(PlayerProfile profile, int index)
        {
            if (index < 0 || index >= CarLooks.Paints.Length) return PurchaseResult.Unknown;
            if (profile.paint == index) return PurchaseResult.AlreadyOwned;
            if (!profile.TrySpend(CarLooks.PaintPrice)) return PurchaseResult.NotEnoughMoney;
            profile.paint = index;
            return PurchaseResult.Ok;
        }

        /// <summary>ホイールの色を変える（同じ色なら何もしない）。</summary>
        public static PurchaseResult PaintRims(PlayerProfile profile, int index)
        {
            if (index < 0 || index >= CarLooks.Rims.Length) return PurchaseResult.Unknown;
            if (profile.rim == index) return PurchaseResult.AlreadyOwned;
            if (!profile.TrySpend(CarLooks.RimPrice)) return PurchaseResult.NotEnoughMoney;
            profile.rim = index;
            return PurchaseResult.Ok;
        }

        // ---- 車 ------------------------------------------------------------------

        /// <summary>持っている車の一覧（いま乗っている車が先頭）。</summary>
        public static List<string> OwnedCars(PlayerProfile profile)
        {
            // ストーリーの序章で車を選ぶまでは、いま乗っている車が空（借りた車で走る）。空は持っている車に数えない
            var list = new List<string>();
            if (profile.HasCar) list.Add(profile.currentCar);
            foreach (StoredCar c in profile.storedCars)
                if (!string.IsNullOrEmpty(c.carId) && !list.Contains(c.carId)) list.Add(c.carId);
            return list;
        }

        public static bool OwnsCar(PlayerProfile profile, string carId) => OwnedCars(profile).Contains(carId);

        /// <summary>
        /// その車が、いまガレージで売っているか。ストーリーをクリアしたら買える車（御堂の車）は、クリアするまで売っていない
        /// （ユーザー: 「プレイヤーはクリア後に変えるようになる感じにしたい」、2026-12-07）。
        /// </summary>
        public static bool OnSale(PlayerProfile profile, CarModel model) => !model.afterStoryClear || profile.story.cleared;

        /// <summary>車を買う（買ったらその車に乗り換える）。セッティングはその車の値から始まる。</summary>
        public static PurchaseResult BuyCar(PlayerProfile profile, string carId)
        {
            CarModel model = CarCatalog.Models.Find(m => m.id == carId);
            if (model == null) return PurchaseResult.Unknown;
            if (OwnsCar(profile, carId)) return PurchaseResult.AlreadyOwned;
            if (!OnSale(profile, model)) return PurchaseResult.NotOnSale;
            if (!profile.TrySpend(model.price)) return PurchaseResult.NotEnoughMoney;
            CarSpec spec = model.create();
            profile.storedCars.Add(new StoredCar { carId = carId, tuning = TuningSetup.FromSpec(spec), paint = model.defaultPaint });
            UnityEngine.Object.DestroyImmediate(spec);
            return SwitchCar(profile, carId);
        }

        /// <summary>持っている車に乗り換える。いまの車のパーツ・タイヤ・セッティング・色はしまっておき、乗る車のものを出す。</summary>
        public static PurchaseResult SwitchCar(PlayerProfile profile, string carId)
        {
            if (profile.currentCar == carId) return PurchaseResult.Ok;
            StoredCar target = profile.storedCars.Find(c => c.carId == carId);
            if (target == null) return PurchaseResult.NotOwned;
            profile.storedCars.Remove(target);
            profile.storedCars.Add(new StoredCar
            {
                carId = profile.currentCar,
                ownedParts = profile.ownedParts,
                installedParts = profile.installedParts,
                tireCompound = profile.tireCompound,
                tuning = profile.tuning,
                tires = profile.tires,
                paint = profile.paint,
                rim = profile.rim,
                wingStyle = profile.wingStyle
            });
            profile.currentCar = target.carId;
            profile.ownedParts = target.ownedParts ?? new List<string>();
            profile.installedParts = target.installedParts ?? new List<string>();
            profile.tireCompound = string.IsNullOrEmpty(target.tireCompound) ? "sport" : target.tireCompound;
            profile.tuning = target.tuning ?? new TuningSetup();
            profile.tires = target.tires ?? new List<TireState>();
            profile.paint = target.paint;
            profile.rim = target.rim;
            profile.wingStyle = target.wingStyle;
            return PurchaseResult.Ok;
        }

        /// <summary>このセッティングの項目は、いまの部品で調整できるか。</summary>
        public static bool CanTune(PlayerProfile profile, string field)
        {
            PartCategory? required = TuningSetup.RequiredPart(field);
            return required == null || HasCategory(profile, required.Value);
        }
    }
}
