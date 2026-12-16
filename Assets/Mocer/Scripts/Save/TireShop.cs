using Mocer.Garage;
using Mocer.Hud;
using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.Save
{
    /// <summary>
    /// タイヤの購入（新品への交換）。所持金から代金を払う。
    /// コースでは N キー / 十字キー上で、いま履いている種類の新品を買える。種類を変えるのはガレージで。
    /// </summary>
    public static class TireShop
    {
        /// <summary>いま履いている種類のタイヤ4本の値段（円）。</summary>
        public static long Price => PartCatalog.FindTire(GameProfile.Current.tireCompound).price;

        /// <summary>
        /// 交換どきの摩耗（0〜1）。これ以上減ったタイヤがあれば、画面とガレージで交換をすすめる。
        /// 8割を過ぎると、グリップが急に落ちる（TireModel.WearProgress）ため。
        /// </summary>
        public const float ReplaceSoonWear = 0.8f;

        /// <summary>
        /// 4本のうち、いちばん減っているタイヤの番号（0=左前, 1=右前, 2=左後, 3=右後）と、その摩耗（0〜1）。
        /// </summary>
        public static int MostWorn(VehicleController car, out float wear)
        {
            int index = 0;
            wear = 0f;
            if (car == null || car.tires == null) return index;
            for (int i = 0; i < car.tires.Length; i++)
            {
                if (car.tires[i].wear > wear)
                {
                    wear = car.tires[i].wear;
                    index = i;
                }
            }
            return index;
        }

        /// <summary>同じ種類の新品に交換する。お金が足りなければ何もせず false。</summary>
        public static bool TryBuy(VehicleController car, PlayerProfile profile)
        {
            if (GarageLogic.BuyTires(profile, profile.tireCompound) != PurchaseResult.Ok) return false;
            car.FitNewTires();
            ProfileTireLink.Store(car, profile);
            return true;
        }

        /// <summary>
        /// いまタイヤを買えないときの理由（買えるときは null）。
        /// ストーリーの公式戦（StoryRace）の途中は買えない: 3 周のタイヤの持ちも勝負のうちで、
        /// スタートとやり直しのたびに、チームが新品を用意するため（2026-12-16）。
        /// </summary>
        public static string BlockedReason =>
            Mocer.Story.StoryDirector.Current != null && Mocer.Story.StoryDirector.Current.Race != null
                ? "公式戦の途中は、タイヤを替えられません（スタートのたびに、チームが新品を用意します）"
                : Mocer.Story.StoryDirector.Current != null && Mocer.Story.StoryDirector.Current.Contest != null
                ? "大会の途中は、タイヤを替えられません（1 本ごとに、チームが新品を用意します）"
                : null;

        /// <summary>プレイヤーが買うとき（お知らせを出して、セーブする）。</summary>
        public static void BuyFromPlayer(VehicleController car)
        {
            if (BlockedReason != null)
            {
                GameMessages.Post(BlockedReason, 3f);
                return;
            }
            PlayerProfile profile = GameProfile.Current;
            long price = PartCatalog.FindTire(profile.tireCompound).price;
            if (TryBuy(car, profile))
            {
                GameProfile.Save();
                GameMessages.Post($"新品タイヤに交換しました（-¥{price:N0}）  所持金 ¥{profile.money:N0}", new Color(0.5f, 1f, 0.6f));
            }
            else
            {
                GameMessages.Post($"お金が足りません（タイヤ ¥{price:N0} / 所持金 ¥{profile.money:N0}）", new Color(1f, 0.5f, 0.4f));
            }
        }
    }
}
