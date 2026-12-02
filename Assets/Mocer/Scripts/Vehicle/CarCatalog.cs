using System;
using System.Collections.Generic;

namespace Mocer.Vehicle
{
    /// <summary>買える車の一覧（どれも架空の車）。</summary>
    public class CarModel
    {
        public string id;
        public string name;
        public long price;           // 0 なら最初から持っている
        public string description;
        public Func<CarSpec> create;
        public int defaultPaint;     // 買ったときのボディの色（CarLooks.Paints の番号）
    }

    public static class CarCatalog
    {
        public const string StarterId = "kaze200t";

        public static readonly List<CarModel> Models = new List<CarModel>
        {
            new CarModel { id = StarterId, name = "Kaze 200T", price = 0, create = CarSpecFactory.CreateFRTurboCoupe,
                           description = "FR・2.0Lターボ・約250馬力。ドリフトの定番の形。最初の1台" },
            new CarModel { id = "tsumuji16v", name = "Tsumuji 16V", price = 60000, create = CarSpecFactory.CreateFFHatch, defaultPaint = 1,
                           description = "FF・1.6L高回転・約170馬力・1060kg。安定していて扱いやすい。ドリフトは苦手" },
            new CarModel { id = "kogarashi", name = "Kogarashi S", price = 90000, create = CarSpecFactory.CreateFRRoadster, defaultPaint = 5,
                           description = "FR・1.8L・約150馬力・1020kg。軽くて素直。パワーは小さいがドリフトの練習にちょうどいい" },
            new CarModel { id = "hibari", name = "Hibari MR", price = 150000, create = CarSpecFactory.CreateMRSports, defaultPaint = 7,
                           description = "MR・1.8L高回転・約190馬力・1000kg。よく曲がるが、限界を超えると急に回る" },
            new CarModel { id = "ikazuchi", name = "Ikazuchi 4WD", price = 260000, create = CarSpecFactory.CreateAWDSedan, defaultPaint = 4,
                           description = "4WD・2.0Lターボ・約300馬力・1420kg。立ち上がりと雨に強い。サイドブレーキで向きは変えられるが、ドリフトは続けにくい" },
            new CarModel { id = "oboro", name = "Oboro GT", price = 380000, create = CarSpecFactory.CreateFRGT, defaultPaint = 3,
                           description = "FR・ツインターボ・約320馬力・1480kg。いちばん速いが、重くて止まりにくい" },
        };

        public static CarModel Find(string id) => Models.Find(m => m.id == id) ?? Models[0];

        /// <summary>その車の、パーツを付けていない性能データを作る。</summary>
        public static CarSpec Create(string id) => Find(id).create();
    }
}
