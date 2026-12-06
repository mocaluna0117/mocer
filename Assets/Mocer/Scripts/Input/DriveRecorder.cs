using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Mocer.Hud;
using Mocer.Race;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Mocer.Controls
{
    /// <summary>
    /// プレイヤーの走り（キーの入力・補助の働き・車の動き）を、CSV ファイルに記録する。
    /// ドリフトの手応えを直すとき、言葉の感想だけでは原因がわかりにくいので、実際の操作を記録して調べるために使う。
    ///
    /// ・記録する場所: セーブと同じフォルダの drive_logs（Mac では ~/Library/Application Support/DefaultCompany/MOCER/drive_logs）
    /// ・1 秒に 50 回、1 行ずつ書く。シーンを開くたびに新しいファイルにし、新しいものから 15 個だけ残す
    /// ・B キー（ゲームパッドは十字キーの下）で「印」をつけられる。「ここで回った」「ここが難しかった」ときに押す
    ///
    /// プレイヤーの車（PlayerDriverInput が付いている車）に自動で付く。テストの間は止めておく（Enabled = false）。
    /// 列の意味は、ファイルの先頭の「#」で始まる行に書いてある。読み取りには Tools/drive_log_summary.py を使う。
    /// </summary>
    [RequireComponent(typeof(VehicleController))]
    [DefaultExecutionOrder(100)] // 車の物理（VehicleController）のあとに動かして、そのステップの入力と結果をそろえて書く
    public class DriveRecorder : MonoBehaviour
    {
        /// <summary>記録するか。テストでは false にする（本物の記録のフォルダに書かないため）。</summary>
        public static bool Enabled = true;

        /// <summary>記録を書くフォルダを変える（テスト用）。null なら通常の場所。</summary>
        public static string FolderOverride;

        /// <summary>記録を書くフォルダ。</summary>
        public static string Folder => FolderOverride ?? Path.Combine(Application.persistentDataPath, "drive_logs");

        /// <summary>残しておくファイルの数（古いものから消す）。</summary>
        public const int KeepFiles = 15;

        [Tooltip("物理の計算（1 秒に 100 回）の何回に 1 回書くか。2 なら 1 秒に 50 回")]
        [Min(1)] public int sampleEvery = 2;

        [Tooltip("1 つのファイルに書く長さ [分]。これを超えたら新しいファイルにする（ファイルが大きくなりすぎないように）")]
        public float splitMinutes = 15f;

        /// <summary>いま書いているファイル（書いていなければ null）。</summary>
        public string FilePath { get; private set; }

        /// <summary>このシーンでつけた印の数。</summary>
        public int MarkCount { get; private set; }

        VehicleController vehicle;
        PlayerDriverInput input;
        CourseSession session;
        StreamWriter writer;
        int step;
        float fileStart, lastFlush;
        float hitSinceLast;   // 前の行から後に、壁にぶつかった強さの最大 [N·s]
        string pendingEvent;  // 次の行に書く出来事（リセットなど）
        int pendingMark;      // 次の行に書く印の番号
        readonly StringBuilder line = new StringBuilder(320);
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        void Start()
        {
            if (!Enabled)
            {
                enabled = false;
                return;
            }
            vehicle = GetComponent<VehicleController>();
            input = GetComponent<PlayerDriverInput>();
            // コースのある場面では、コース上の位置も書く（テスト広場には無い）
            session = FindObjectsByType<CourseSession>(FindObjectsSortMode.None).FirstOrDefault(s => s.car == vehicle);
            vehicle.WallHit += OnWallHit;
            try
            {
                OpenFile();
            }
            catch (Exception e)
            {
                // 記録が書けなくても、ゲームは続けられるようにする
                Debug.LogWarning($"走りの記録を始められませんでした: {e.Message}");
                writer = null;
                enabled = false;
            }
        }

        void OnWallHit(float impulse) => hitSinceLast = Mathf.Max(hitSinceLast, impulse);

        /// <summary>「ここ」の印をつける（B キー / 十字キーの下）。</summary>
        public void AddMark()
        {
            if (writer == null)
            {
                GameMessages.Post("走りの記録は止まっています", 2f);
                return;
            }
            MarkCount++;
            pendingMark = MarkCount;
            writer.Flush(); // 印をつけたところまでは、すぐファイルに残す
            GameMessages.Post($"走りの記録に印をつけました（{MarkCount} 個目）", 2f);
        }

        /// <summary>出来事（リセット・補助の入切など）を次の行に書く。</summary>
        public void AddEvent(string name)
        {
            pendingEvent = string.IsNullOrEmpty(pendingEvent) ? name : pendingEvent + "+" + name;
        }

        void FixedUpdate()
        {
            if (writer == null || vehicle == null || !vehicle.IsReady) return;
            step++;
            // 印と出来事は、間引きに関係なくその場で書く（取りこぼさないように）
            if (step % sampleEvery != 0 && pendingMark == 0 && string.IsNullOrEmpty(pendingEvent)) return;

            WriteRow();
            if (Time.fixedTime - lastFlush > 2f)
            {
                writer.Flush();
                lastFlush = Time.fixedTime;
            }
            if (Time.fixedTime - fileStart > splitMinutes * 60f)
            {
                CloseFile();
                OpenFile();
            }
        }

        void OpenFile()
        {
            string folder = Folder;
            Directory.CreateDirectory(folder);
            DeleteOldFiles(folder, KeepFiles - 1); // これから作る 1 つと合わせて KeepFiles 個にする

            string scene = SceneManager.GetActiveScene().name;
            string stem = $"{DateTime.Now:yyyyMMdd_HHmmss}_{scene}";
            string path = Path.Combine(folder, stem + ".csv");
            for (int i = 2; File.Exists(path); i++) path = Path.Combine(folder, $"{stem}_{i}.csv");

            writer = new StreamWriter(path, false, new UTF8Encoding(false));
            FilePath = path;
            fileStart = lastFlush = Time.fixedTime;
            step = 0;

            CarSpec spec = vehicle.spec;
            string device = input == null ? "-" : input.UsingKeyboard ? "キーボード" : "ゲームパッド";
            writer.WriteLine("# MOCER 走りの記録 v1");
            writer.WriteLine($"# 日時: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            writer.WriteLine($"# シーン: {scene}");
            writer.WriteLine($"# 車: {(spec != null ? spec.displayName : "-")}（{(spec != null ? spec.drivetrain.LayoutName : "-")}） 切れ角 {(spec != null ? spec.steering.maxAngleDeg : 0f):0}°");
            // 試走で値を変えて比べるしくみ（アッカーマン・アクセルの効き方・AT）の値も残す。
            // 記録だけではどの値で走ったか分からず、走った順番から推し量るしかなかったため（2026-12-07）
            if (spec != null)
                writer.WriteLine($"# 試しの設定: アッカーマン率 {spec.steering.ackermann:0.00} / アクセルの効き方 {spec.engine.throttleProgression:0.00} / " +
                                 $"AT 空転中も上限で上げる {(spec.gearbox.upshiftAtLimiterWhileSliding ? "入" : "切")}");
            writer.WriteLine($"# 操作: {device} / キー配置:{(input != null ? input.Layout.displayName : "-")} / ドリフト補助: {(input != null && input.DriftAssist ? "入" : "切")}");
            writer.WriteLine("# 列: t=秒 ev=出来事 mark=印の番号 kmh=速さ gear=ギア rpm=エンジン回転 dev=K(キーボード)/P(ゲームパッド)");
            writer.WriteLine("#     in_*=押したキー（steer 右+ / thr アクセル / brk ブレーキ / hb サイドブレーキ）");
            writer.WriteLine("#     steer_deg=前輪の角度（右+） thr/brk/hb=補助のあとで車に渡した値");
            writer.WriteLine("#     drift=ドリフト角（右へ流れると+） slip_f/slip_r=前輪/後輪の横すべり角 yaw=回転の速さ[度/秒] latg=横G");
            writer.WriteLine("#     guard=スピン抑制でアクセルを絞った割合 tcut=発進の空転抑制 lowgrip=後輪のグリップの落ち具合 dstart=ドリフト補助がサイドブレーキを引いている dassist=ドリフト補助 入");
            writer.WriteLine("#     spin_r=後輪の空転（滑り率） wear_r/temp_r=後輪の摩耗[%]/温度[℃] hit=壁にぶつかった強さ x/z=位置 head=車の向き[度]");
            writer.WriteLine("#     track_d=コース上の位置[m] track_lat=中心線からのずれ[m]（右+） lock=操作できない間（カウントダウンなど） at=AT");
            writer.WriteLine("t,ev,mark,kmh,gear,rpm,dev,in_steer,in_thr,in_brk,in_hb,steer_deg,thr,brk,hb,drift,slip_f,slip_r,yaw,latg," +
                             "guard,tcut,lowgrip,dstart,dassist,spin_r,wear_r,temp_r,hit,x,z,head,track_d,track_lat,lock,at");
        }

        void WriteRow()
        {
            RawInput raw = input != null ? input.LastInput : default;
            DriverCommand cmd = vehicle.command;
            DriveAssist assist = input != null ? input.Assist : null;
            WheelState[] w = vehicle.Wheels;
            TireState[] tires = vehicle.tires;
            Vector3 pos = transform.position;

            line.Clear();
            F(Time.fixedTime - fileStart, "0.00");
            S(pendingEvent ?? "");
            I(pendingMark);
            F(vehicle.SpeedKmh, "0.0");
            I(vehicle.Powertrain.Gear);
            I(Mathf.RoundToInt(vehicle.Powertrain.EngineRpm));
            S(input == null ? "-" : input.UsingKeyboard ? "K" : "P");
            F(raw.steer, "0.##"); F(raw.throttle, "0.##"); F(raw.brake, "0.##"); F(raw.handbrake, "0.##");
            F(vehicle.SteerAngleDeg, "0.0");
            F(cmd.throttle, "0.##"); F(cmd.brake, "0.##"); F(cmd.handbrake, "0.##");
            F(vehicle.BodySlipAngleDeg, "0.0");
            F(vehicle.FrontAxleSlipAngleDeg, "0.0");
            F(vehicle.RearAxleSlipAngleDeg, "0.0");
            F(vehicle.Body.angularVelocity.y * Mathf.Rad2Deg, "0");
            F(vehicle.LocalAccelG.x, "0.00");
            F(assist != null ? assist.SpinGuardCut : 0f, "0.##");
            F(assist != null ? assist.TractionCut : 0f, "0.##");
            F(assist != null ? assist.LowGrip : 0f, "0.##");
            I(assist != null && assist.DriftStartActive ? 1 : 0);
            I(input != null && input.DriftAssist ? 1 : 0);
            F(0.5f * (w[2].slipRatio + w[3].slipRatio), "0.00");
            F(50f * (tires[2].wear + tires[3].wear), "0.0");
            F(0.5f * (tires[2].temperature + tires[3].temperature), "0");
            F(hitSinceLast, "0");
            F(pos.x, "0.0"); F(pos.z, "0.0");
            F(transform.eulerAngles.y, "0");
            if (session != null && session.Progress != null)
            {
                F(session.Progress.Distance, "0.0");
                F(session.Progress.Lateral, "0.0");
            }
            else
            {
                S(""); S("");
            }
            I(input != null && input.inputLocked ? 1 : 0);
            I(vehicle.Powertrain.AutoShift ? 1 : 0);
            line.Length--; // 最後の「,」を消す
            writer.WriteLine(line);

            hitSinceLast = 0f;
            pendingEvent = null;
            pendingMark = 0;
        }

        void F(float value, string format) => line.Append(value.ToString(format, Inv)).Append(',');
        void I(int value) => line.Append(value.ToString(Inv)).Append(',');
        void S(string value) => line.Append(value).Append(',');

        void CloseFile()
        {
            if (writer == null) return;
            try
            {
                writer.Flush();
                writer.Dispose();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"走りの記録を閉じられませんでした: {e.Message}");
            }
            writer = null;
        }

        void OnDisable() => CloseFile();

        void OnDestroy()
        {
            CloseFile();
            if (vehicle != null) vehicle.WallHit -= OnWallHit;
        }

        /// <summary>フォルダの中の記録（.csv）を、新しいものから keep 個だけ残して消す。ファイル名の日時で新しさを判断する。</summary>
        public static void DeleteOldFiles(string folder, int keep)
        {
            if (!Directory.Exists(folder)) return;
            string[] files = Directory.GetFiles(folder, "*.csv")
                .OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal)
                .ToArray();
            for (int i = Mathf.Max(0, keep); i < files.Length; i++)
            {
                try
                {
                    File.Delete(files[i]);
                }
                catch (IOException)
                {
                    // ほかのアプリが開いているときなどは、次の機会に消す
                }
            }
        }
    }
}
