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
        public string grade = CarCatalog.GradeMiddle; // 区分（docs/car-lineup.md の「はじめ」「中」など）。ガレージの一覧を区分ごとに分けて見せる

        /// <summary>
        /// ストーリーを最後までクリアしたら、ガレージで買えるようになる車か（御堂の車。2026-12-07）。
        /// それまでは、ガレージの一覧に出ず、買えない（Garage.GarageLogic.OnSale）。
        /// </summary>
        public bool afterStoryClear;
    }

    public static class CarCatalog
    {
        public const string StarterId = "kaze200t";

        /// <summary>区分の名前（docs/car-lineup.md）。序章の終わりに選ぶ安い車が「はじめ」。</summary>
        public const string GradeStarter = "はじめ";
        public const string GradeMiddle = "中";

        /// <summary>ガレージの一覧で、区分を並べる順（安い順）。</summary>
        public static readonly string[] Grades = { GradeStarter, GradeMiddle };

        // 並びは、最初の車（Kaze 200T）のあとは値段の安い順
        // 区分「はじめ」の 6 台は、みな FR・約 120 馬力・同じ値段（2026-12-08、ユーザーが決めた。CarSpecFactory.MakeStarter）
        public static readonly List<CarModel> Models = new List<CarModel>
        {
            new CarModel { id = StarterId, name = "Kaze 200T", price = 0, create = CarSpecFactory.CreateFRTurboCoupe,
                           description = "FR・2.0Lターボ・約250馬力。ドリフトの定番の形。最初の1台" },
            // 「はじめ」の 4 台（ユーザーの四面図 H1〜H4 から。2026-12-07）。値段は docs/car-lineup.md の「はじめ」の幅（¥40,000〜90,000）の中の仮の値
            new CarModel { id = "kazahana", name = "Kazahana 160", price = 60000, create = CarSpecFactory.CreateFRLightCoupe, defaultPaint = 1, grade = GradeStarter,
                           description = "FR・1.6L高回転・約120馬力・1000kg。80 年代の角ばったクーペ。軽くて素直で、基本を覚えやすい" },
            new CarModel { id = "tsumuji16v", name = "Tsumuji 16V", price = 60000, create = CarSpecFactory.CreateFFHatch, defaultPaint = 1, grade = GradeStarter,
                           description = "FR・1.6L高回転・約120馬力・1040kg。ハッチバックを後輪駆動に作り変えた。前が少し重く、落ち着いている" },
            new CarModel { id = "kazakiri", name = "Kazakiri 16M", price = 60000, create = CarSpecFactory.CreateMRLightCoupe, defaultPaint = 2, grade = GradeStarter,
                           description = "FR・1.6L高回転・約120馬力・1000kg。ホイールベースが短く、よく向きを変える。回りすぎに注意" },
            new CarModel { id = "nowaki", name = "Nowaki AWD", price = 60000, create = CarSpecFactory.CreateAWDCoupe, defaultPaint = 6, grade = GradeStarter,
                           description = "FR・1.8Lターボ・約120馬力・1080kg。中くらいの回転から、ターボで力が出る" },
            new CarModel { id = "murakumo", name = "Murakumo 250", price = 60000, create = CarSpecFactory.CreateFRSixCoupe, defaultPaint = 9, grade = GradeStarter,
                           description = "FR・2.5L直列6気筒・約120馬力・1080kg。古い6気筒。低い回転から粘り、滑り出しがゆっくり" },
            new CarModel { id = "kogarashi", name = "Kogarashi S", price = 60000, create = CarSpecFactory.CreateFRRoadster, defaultPaint = 5, grade = GradeStarter,
                           description = "FR・1.8L・約120馬力・1020kg。屋根の無いオープンカー。ホイールベースが短く軽快" },
            new CarModel { id = "hibari", name = "Hibari MR", price = 150000, create = CarSpecFactory.CreateMRSports, defaultPaint = 7,
                           description = "MR・1.8L高回転・約190馬力・1000kg。よく曲がるが、限界を超えると急に回る" },
            new CarModel { id = "ikazuchi", name = "Ikazuchi 4WD", price = 260000, create = CarSpecFactory.CreateAWDSedan, defaultPaint = 4,
                           description = "4WD・2.0Lターボ・約300馬力・1420kg。立ち上がりと雨に強い。サイドブレーキで向きは変えられるが、ドリフトは続けにくい" },
            // 御堂 怜（ライバル）の車（枠 M1。ユーザーの四面図 M1 から。名前はユーザーが選んだ。2026-12-07）。
            // ユーザー: 「プレイヤーはクリア後に変えるようになる感じにしたい」→ ストーリーをクリアするまでは、ガレージに出ない。値段は仮
            new CarModel { id = "yogiri", name = "Yogiri 280R", price = 450000, create = CarSpecFactory.CreateFRTurboSixCoupe, defaultPaint = 2,
                           afterStoryClear = true,
                           description = "FR・2.5L直列6気筒ターボ・約320馬力・1300kg。御堂 怜と同じ型。いちばん速い。よく曲がり、滑らせても後ろが粘る" },
            new CarModel { id = "oboro", name = "Oboro GT", price = 380000, create = CarSpecFactory.CreateFRGT, defaultPaint = 3,
                           description = "FR・ツインターボ・約320馬力・1480kg。いちばん速いが、重くて止まりにくい" },
        };

        public static CarModel Find(string id) => Models.Find(m => m.id == id) ?? Models[0];

        /// <summary>その車の、パーツを付けていない性能データを作る。</summary>
        public static CarSpec Create(string id) => Find(id).create();
    }
}
