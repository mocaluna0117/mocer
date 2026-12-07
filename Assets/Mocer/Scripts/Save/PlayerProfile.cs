using System;
using System.Collections.Generic;
using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.Save
{
    /// <summary>イベント1つぶんの自己ベスト。</summary>
    [Serializable]
    public class EventRecord
    {
        public string eventId;

        [Tooltip("タイムアタックの自己ベスト [秒]（記録なしは -1）")]
        public float bestTime = -1f;

        [Tooltip("ドリフトの自己ベスト得点（記録なしは -1）")]
        public long bestScore = -1;

        [Tooltip("取ったことのある一番良いランク（S/A/B/C。なしは空）")]
        public string bestRank = "";

        [Tooltip("走った回数")]
        public int runs;

        [Tooltip("レースの最高順位（記録なしは0）")]
        public int bestPosition;
    }

    /// <summary>持っている車のうち、いま乗っていない車のデータ（乗り換えるときに入れ替える）。</summary>
    [Serializable]
    public class StoredCar
    {
        public string carId;
        public List<string> ownedParts = new List<string>();
        public List<string> installedParts = new List<string>();
        public string tireCompound = "sport";
        public Mocer.Garage.TuningSetup tuning = new Mocer.Garage.TuningSetup();
        public List<TireState> tires = new List<TireState>();
        public int paint;
        public int rim;
        public int wingStyle;
    }

    /// <summary>
    /// ストーリーの進み（2026-12-07）。ストーリーとフリー走行は 1 つのセーブを使う（ユーザーが選んだ）。
    /// ストーリーを始めると、セーブを新しくする（前のセーブは別のファイルに残す。StoryLogic.StartNewStory）。
    /// </summary>
    [Serializable]
    public class StoryState
    {
        [Tooltip("ストーリーを始めたか（始めていない古いセーブは false）")]
        public bool started;

        [Tooltip("いまの章（0 = 序章）")]
        public int chapter;

        [Tooltip("いまの章の、何番目の出来事か（Mocer.Story.StoryChapters の並び。途中でやめたら、この出来事の最初から）")]
        public int step;

        [Tooltip("鷲尾に借りているお金（円）。序章で車を選んだときの値段")]
        public long debt;

        [Tooltip("ストーリーで、いちばん最近の峠バトルに勝ったか（話の上で負ける勝負に勝ったとき、次の会話を分けるのに使う）")]
        public bool lastWon;

        [Tooltip("ストーリーを最後（終章）まで終えたか。終えると、御堂の車（Yogiri 280R）がガレージで買えるようになる。" +
                 "終章ができたら、そこで true にする（いまは序章だけなので、まだ true にならない。2026-12-07）")]
        public bool cleared;
    }

    /// <summary>
    /// プレイヤーのセーブデータ。所持金・自己ベスト・タイヤの状態・設定をまとめて JSON で保存する。
    /// パーツ・タイヤ・セッティング・色は「いま乗っている車」のもの。ほかに持っている車のぶんは storedCars にしまってある。
    /// 項目を増やしても古いセーブが読めるよう、足りない項目は初期値になる。
    /// </summary>
    [Serializable]
    public class PlayerProfile
    {
        public const int CurrentVersion = 1;
        public const long StartingMoney = 30000;

        public int version = CurrentVersion;

        [Tooltip("所持金（円）")]
        public long money = StartingMoney;

        [Tooltip("これまでに稼いだ賞金の合計（円）")]
        public long totalEarned;

        public List<EventRecord> records = new List<EventRecord>();

        [Tooltip("いま乗っている車のタイヤの状態（左前・右前・左後・右後）。空ならまだ記録なし")]
        public List<TireState> tires = new List<TireState>();

        [Tooltip("キーボードのキー配置の名前")]
        public string keyboardLayout = "";

        [Tooltip("ドリフトのきっかけ補助（コーナーで曲がるキーと↑を押し続けると、自動でサイドブレーキを一瞬引く）")]
        public bool driftAssist = true;

        /// <summary>走行ライン（路面の矢印。緑=そのまま / 赤=ブレーキ）を表示するか。</summary>
        public bool showDrivingLine = true;

        /// <summary>全体の音量 0〜1。</summary>
        public float masterVolume = 0.6f;

        [Tooltip("峠バトルの相手の強さ（0=ルーキー, 1=中級, 2=走り屋）")]
        public int battleLevel = 1;

        [Tooltip("サーキットレースのクラス（0=ルーキー, 1=中級, 2=走り屋）")]
        public int raceLevel = 1;

        [Tooltip("ドラッグレースの相手の強さ（0=ルーキー, 1=中級, 2=走り屋）")]
        public int dragLevel = 0;

        [Tooltip("ドラッグレースの勝負の形（0=1本勝負, 1=3本勝負）")]
        public int dragFormat = 0;

        [Tooltip("ドラッグレースのスタートの合図（0=信号の柱, 1=人が振り下ろす）")]
        public int dragSignal = 0;

        [Tooltip("ドラッグレースの変速（0=MT で自分でシフト（ふだん）, 1=AT）。ほかのコースはいつも AT で始まり、ここには関係しない")]
        public int dragShift = 0;

        [Tooltip("持っているパーツ（パーツの識別名）")]
        public List<string> ownedParts = new List<string>();

        [Tooltip("車に付けているパーツ（1種類につき1つ）")]
        public List<string> installedParts = new List<string>();

        [Tooltip("いま付けているタイヤの種類")]
        public string tireCompound = "sport";

        [Tooltip("セッティング")]
        public Mocer.Garage.TuningSetup tuning = new Mocer.Garage.TuningSetup();

        [Tooltip("いま乗っている車（CarCatalog の識別名）")]
        public string currentCar = "kaze200t";

        [Tooltip("いま乗っている車のボディの色（CarLooks.Paints の番号）")]
        public int paint;

        [Tooltip("いま乗っている車のホイールの色（CarLooks.Rims の番号）")]
        public int rim;

        [Tooltip("いま乗っている車の GT ウイングの形（CarLooks.WingStyles の番号。3D モデルのある車でフルエアロのときだけ見える）")]
        public int wingStyle;

        [Tooltip("持っている車のうち、いま乗っていない車")]
        public List<StoredCar> storedCars = new List<StoredCar>();

        [Tooltip("ストーリーの進み")]
        public StoryState story = new StoryState();

        /// <summary>自分の車を持っているか（ストーリーの序章で車を選ぶまでは持っていない。いま乗っている車が空）。</summary>
        public bool HasCar => !string.IsNullOrEmpty(currentCar);

        /// <summary>イベントの記録（無ければ作る）。</summary>
        public EventRecord RecordFor(string eventId)
        {
            foreach (EventRecord r in records)
                if (r.eventId == eventId) return r;
            var record = new EventRecord { eventId = eventId };
            records.Add(record);
            return record;
        }

        /// <summary>記録があればそれを、無ければ null を返す（作らない）。</summary>
        public EventRecord FindRecord(string eventId)
        {
            foreach (EventRecord r in records)
                if (r.eventId == eventId) return r;
            return null;
        }

        /// <summary>お金を払う。足りなければ何もせず false。</summary>
        public bool TrySpend(long amount)
        {
            if (amount < 0 || money < amount) return false;
            money -= amount;
            return true;
        }

        public void Earn(long amount)
        {
            if (amount <= 0) return;
            money += amount;
            totalEarned += amount;
        }
    }
}
