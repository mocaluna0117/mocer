using Mocer.Hud;
using Mocer.Save;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Mocer.Controls
{
    /// <summary>
    /// プレイヤーの入力（ゲームパッド／キーボード）を読んで、車に指示（DriverCommand）を渡す。
    /// 最後に使ったデバイスに合わせて、補正の設定（ControlProfile）を自動で切り替える。
    ///
    /// ゲームパッド:
    ///   左スティック=ステアリング / RT=アクセル / LT=ブレーキ
    ///   A(×)=サイドブレーキ / B(○)=シフトアップ / X(□)=シフトダウン
    ///   LB(L1)=クラッチ / Y(△)=AT・MT切替 / Select=車をリセット
    ///   十字キー左=ABS切替 / 十字キー右=TCS切替 / 十字キー上=新品タイヤを買う / 十字キー下=走りの記録に印をつける
    /// キーボード:
    ///   ハンドル・アクセル・ブレーキ・サイドブレーキ・クラッチは、キー配置（K で切り替え）で決まる
    ///   E=シフトアップ / Q=シフトダウン / M=AT・MT切替 / R=車をリセット
    ///   1=ABS切替 / 2=TCS切替 / F=ドリフト補助の切替 / N=新品タイヤを買う / K=キー配置の切り替え / G=ガレージへ
    ///   B=走りの記録に印をつける（DriveRecorder）
    /// </summary>
    [RequireComponent(typeof(VehicleController))]
    [DefaultExecutionOrder(-10)] // 車の物理（VehicleController）より先に動かして、同じステップで指示が届くようにする
    public class PlayerDriverInput : MonoBehaviour
    {
        [Header("ゲームパッド用の補正")]
        public ControlProfile gamepad = ControlProfile.Gamepad();

        [Header("キーボード用の補正")]
        public ControlProfile keyboard = ControlProfile.Keyboard();

        [Header("コントローラーの振動")]
        [Tooltip("タイヤの滑りを振動で伝える（対応していないコントローラーでは何も起きない）")]
        public bool rumble = true;
        [Range(0f, 1f)] public float rumbleStrength = 0.6f;

        /// <summary>いまのキーボードのキー配置。</summary>
        public KeyboardLayout Layout { get; private set; } = KeyboardLayouts.Default;

        /// <summary>いまキーボードで操作しているか（表示用）。</summary>
        public bool UsingKeyboard { get; private set; } = true;

        /// <summary>補助がアクセルを絞っている割合 0〜1（表示用）。スピン抑制と発進時の空転抑制の大きいほう。</summary>
        public float SpinGuardCut => Mathf.Max(assist.SpinGuardCut, assist.TractionCut);

        /// <summary>
        /// true の間は操作を受け付けず、ブレーキを踏んで止まっている（バトルのカウントダウン中やゴール後）。
        /// 車の物理より先（このスクリプトの FixedUpdate）で効くので、止めるのが1ステップ遅れることはない。
        /// </summary>
        public bool inputLocked;

        [Tooltip("操作を止めている間、走っていればこの強さでブレーキをかける")]
        public float lockedBrake = 1f;

        /// <summary>ドリフトのきっかけ補助が入っているか。</summary>
        public bool DriftAssist { get; private set; } = true;

        /// <summary>ドリフトのきっかけ補助が、いまサイドブレーキを引いているか（表示用）。</summary>
        public bool DriftAssistActive => assist.DriftStartActive;

        /// <summary>
        /// ドリフトのきっかけ補助は「入」だが、タイヤのすり減り・雨・熱ダレで後輪のグリップが落ちているため、
        /// いまはお休みしているか（表示用）。お休み中は「入」でも「切」でも走りは同じになる。
        /// </summary>
        public bool DriftAssistPaused => DriftAssist && assist.DriftStartPaused;

        /// <summary>最後に読んだ入力（補助をかける前。走りの記録用）。</summary>
        public RawInput LastInput => latestInput;

        /// <summary>入力に補正をかけている補助（走りの記録で、補助の働きを読むため）。</summary>
        public DriveAssist Assist => assist;

        readonly DriveAssist assist = new DriveAssist();
        RawInput latestInput; // Update で読んだ最新の入力。FixedUpdate で補正をかけて車に渡す
        VehicleController vehicle;
        DriveRecorder recorder;
        Gamepad rumblingPad;

        void Awake()
        {
            vehicle = GetComponent<VehicleController>();
            // 前の版で作ったシーンには、古い補正の設定が保存されている。新しい初期値に置き換える
            if (keyboard == null || keyboard.version < ControlProfile.CurrentVersion) keyboard = ControlProfile.Keyboard();
            if (gamepad == null || gamepad.version < ControlProfile.CurrentVersion) gamepad = ControlProfile.Gamepad();
            // プレイヤーの車には、ガレージのパーツとセッティングを反映し、タイヤの摩耗はセーブする（付いていなければ付ける）
            if (GetComponent<Mocer.Garage.PlayerCarBuild>() == null) gameObject.AddComponent<Mocer.Garage.PlayerCarBuild>();
            if (GetComponent<ProfileTireLink>() == null) gameObject.AddComponent<ProfileTireLink>();
            // 走りの記録（テストの間は DriveRecorder.Enabled = false なので、付いても何も書かない）
            recorder = GetComponent<DriveRecorder>();
            if (recorder == null) recorder = gameObject.AddComponent<DriveRecorder>();
        }

        void Start()
        {
            Layout = KeyboardLayouts.Find(GameProfile.Current.keyboardLayout);
            DriftAssist = GameProfile.Current.driftAssist;
            ApplyDriftAssist();
        }

        // きっかけ補助はキーボードだけ（ゲームパッドはアクセルやスティックを加減できるので使わない）
        void ApplyDriftAssist()
        {
            keyboard.driftStart = DriftAssist;
            gamepad.driftStart = false;
        }

        /// <summary>ドリフトのきっかけ補助を入/切して、セーブする。</summary>
        public void ToggleDriftAssist()
        {
            DriftAssist = !DriftAssist;
            ApplyDriftAssist();
            GameProfile.Current.driftAssist = DriftAssist;
            GameProfile.Save();
            if (recorder != null) recorder.AddEvent(DriftAssist ? "assist_on" : "assist_off");
            GameMessages.Post(DriftAssist
                ? "ドリフト補助: 入（キーボードで、コーナーで曲がるキーと↑を押し続けると、自動でサイドブレーキを一瞬引いてお尻を出す）"
                : "ドリフト補助: 切（自分でサイドブレーキやアクセルでお尻を出す）", 5f);
        }

        /// <summary>ガレージのシーンへ戻る（タイヤの状態などはシーンを抜けるときに保存される）。</summary>
        public void GoToGarage()
        {
            if (Mocer.Story.StoryDirector.Active)
            {
                // ストーリーの途中は、ガレージへ行けない（序章は借りた車で走る）
                GameMessages.Post("ストーリーの途中は、ガレージへ行けません", 3f);
                return;
            }
            if (!Application.CanStreamedLevelBeLoaded("Garage"))
            {
                GameMessages.Post("ガレージのシーンがありません（メニューの「すべてのシーンを作成」で作れます）", new Color(1f, 0.5f, 0.4f));
                return;
            }
            UnityEngine.SceneManagement.SceneManager.LoadScene("Garage");
        }

        /// <summary>次のキー配置に切り替えて、セーブする。</summary>
        public void NextLayout()
        {
            Layout = KeyboardLayouts.Next(Layout);
            GameProfile.Current.keyboardLayout = Layout.id;
            GameProfile.Save();
            GameMessages.Post($"キー配置: {Layout.displayName}（ブレーキ {KeyboardLayout.Describe(Layout.brake)}）", 4f);
        }

        /// <summary>設定画面で変えたキー配置とドリフト補助を、セーブから読み直す。</summary>
        public void ReloadSettings()
        {
            Layout = KeyboardLayouts.Find(GameProfile.Current.keyboardLayout);
            DriftAssist = GameProfile.Current.driftAssist;
            ApplyDriftAssist();
        }

        void Update()
        {
            if (vehicle == null || !vehicle.IsReady) return;
            if (Mocer.Core.GamePause.InputBlocked)
            {
                StopRumble();
                return;
            }

            Gamepad pad = Gamepad.current;     // つながっているゲームパッド（無ければ null）
            Keyboard keys = Keyboard.current;  // キーボード（無ければ null）

            var padInput = new RawInput();
            var keyInput = new RawInput();
            bool shiftUp = false, shiftDown = false, toggleAuto = false, reset = false;
            bool toggleAbs = false, toggleTcs = false, newTires = false, toGarage = false, toggleDrift = false, mark = false;

            if (pad != null)
            {
                padInput.steer = pad.leftStick.x.ReadValue();
                padInput.throttle = pad.rightTrigger.ReadValue();
                padInput.brake = pad.leftTrigger.ReadValue();
                padInput.handbrake = pad.buttonSouth.isPressed ? 1f : 0f;
                padInput.clutch = pad.leftShoulder.isPressed ? 1f : 0f;
                shiftUp = pad.buttonEast.wasPressedThisFrame;
                shiftDown = pad.buttonWest.wasPressedThisFrame;
                toggleAuto = pad.buttonNorth.wasPressedThisFrame;
                reset = pad.selectButton.wasPressedThisFrame;
                toggleAbs = pad.dpad.left.wasPressedThisFrame;
                toggleTcs = pad.dpad.right.wasPressedThisFrame;
                newTires = pad.dpad.up.wasPressedThisFrame;
                mark = pad.dpad.down.wasPressedThisFrame;
            }

            if (keys != null)
            {
                KeyboardLayout l = Layout;
                if (KeyboardLayout.AnyPressed(keys, l.steerLeft)) keyInput.steer -= 1f;
                if (KeyboardLayout.AnyPressed(keys, l.steerRight)) keyInput.steer += 1f;
                if (KeyboardLayout.AnyPressed(keys, l.throttle)) keyInput.throttle = 1f;
                if (KeyboardLayout.AnyPressed(keys, l.brake)) keyInput.brake = 1f;
                if (KeyboardLayout.AnyPressed(keys, l.handbrake)) keyInput.handbrake = 1f;
                if (KeyboardLayout.AnyPressed(keys, l.clutch)) keyInput.clutch = 1f;
                if (keys.kKey.wasPressedThisFrame) NextLayout();
                toGarage |= keys.gKey.wasPressedThisFrame;
                shiftUp |= keys.eKey.wasPressedThisFrame;
                shiftDown |= keys.qKey.wasPressedThisFrame;
                toggleAuto |= keys.mKey.wasPressedThisFrame;
                reset |= keys.rKey.wasPressedThisFrame;
                toggleAbs |= keys.digit1Key.wasPressedThisFrame;
                toggleTcs |= keys.digit2Key.wasPressedThisFrame;
                toggleDrift |= keys.fKey.wasPressedThisFrame;
                newTires |= keys.nKey.wasPressedThisFrame;
                mark |= keys.bKey.wasPressedThisFrame;
            }

            // 最後に触ったデバイスを「いま使っているデバイス」とみなす
            if (IsActive(keyInput)) UsingKeyboard = true;
            else if (IsActive(padInput)) UsingKeyboard = false;

            if (inputLocked) reset = false; // カウントダウン中などは R で動かせない
            if (reset)
            {
                vehicle.ResetInPlace();
                if (recorder != null) recorder.AddEvent("reset");
                assist.Reset();
                gamepad.steering.Reset();
                keyboard.steering.Reset();
            }
            if (toggleAuto) vehicle.ToggleAutoShift();
            if (toggleAbs) vehicle.ToggleAbs();
            if (toggleTcs) vehicle.ToggleTcs();
            if (toggleDrift) ToggleDriftAssist();
            if (newTires) TireShop.BuyFromPlayer(vehicle); // ストーリーの公式戦の途中は買えない（TireShop.BlockedReason）
            if (toGarage) GoToGarage();
            if (shiftUp)
            {
                vehicle.ShiftUp();
                if (recorder != null) recorder.AddEvent("shift_up");
            }
            if (shiftDown) ShiftDownByHand();
            if (mark && recorder != null) recorder.AddMark();

            latestInput = UsingKeyboard ? keyInput : padInput;
            UpdateRumble(pad);
        }

        float overRevNoticeAt = -999f;

        /// <summary>
        /// 手でシフトダウンする（Q）。AT で回りすぎる速さのときは受け付けず、何 km/h まで落とせば下げられるかを短く知らせる
        /// （続けて押しても、知らせは 1.5 秒に 1 回）。走りの記録にも、押したことと、受け付けなかったことを書く。
        /// </summary>
        void ShiftDownByHand()
        {
            Powertrain pt = vehicle.Powertrain;
            int target = (pt != null ? pt.TargetGear : 1) - 1;
            DownshiftResult result = vehicle.ShiftDown();
            if (recorder != null) recorder.AddEvent(result == DownshiftResult.OverRev ? "shift_down_refused" : "shift_down");
            if (result != DownshiftResult.OverRev || pt == null) return;
            if (Time.unscaledTime - overRevNoticeAt < 1.5f) return;
            overRevNoticeAt = Time.unscaledTime;
            GameMessages.Post($"回りすぎるので {target} 速には落とせません（{pt.RedlineSpeedKmh(target):0}km/h 以下で落とせます）", 1.5f);
        }

        // 補正は物理と同じ一定間隔（1/100秒）で計算する。
        // 画面の描画回数（フレームレート）はパソコンの負荷で変わるので、そちらに合わせると挙動が変わってしまう。
        void FixedUpdate()
        {
            if (vehicle == null || !vehicle.IsReady) return;
            if (inputLocked)
            {
                assist.Reset();
                vehicle.command = DriverCommand.Stop(vehicle.ForwardSpeed, lockedBrake);
                return;
            }
            vehicle.command = assist.Process(UsingKeyboard ? keyboard : gamepad, latestInput, vehicle, Time.fixedDeltaTime);
        }

        static bool IsActive(RawInput input)
        {
            return Mathf.Abs(input.steer) > 0.2f || input.throttle > 0.1f || input.brake > 0.1f
                   || input.handbrake > 0.5f || input.clutch > 0.5f;
        }

        /// <summary>
        /// タイヤの滑り具合を振動で伝える。後輪の滑り=低い振動、前輪の滑り=高い振動。
        /// </summary>
        void UpdateRumble(Gamepad pad)
        {
            if (pad == null || !rumble || UsingKeyboard)
            {
                StopRumble();
                return;
            }

            WheelState[] w = vehicle.Wheels;
            float front = Mathf.Max(SlipAmount(w[0]), SlipAmount(w[1]));
            float rear = Mathf.Max(SlipAmount(w[2]), SlipAmount(w[3]));
            float speedFade = Mathf.InverseLerp(2f, 10f, Mathf.Abs(vehicle.SpeedKmh / 3.6f));
            pad.SetMotorSpeeds(rear * rumbleStrength * speedFade, front * rumbleStrength * speedFade);
            rumblingPad = pad;
        }

        // 限界(=1)を超えてどれだけ滑っているかを 0〜1 で返す
        static float SlipAmount(WheelState w)
        {
            if (!w.grounded || w.tire == null) return 0f;
            float lat = Mathf.Abs(w.slipAngleRad) / (w.tire.peakSlipAngleDeg * Mathf.Deg2Rad);
            float lon = Mathf.Abs(w.slipRatio) / w.tire.peakSlipRatio;
            return Mathf.Clamp01((Mathf.Max(lat, lon) - 1f) * 0.5f);
        }

        void StopRumble()
        {
            if (rumblingPad != null)
            {
                rumblingPad.SetMotorSpeeds(0f, 0f);
                rumblingPad = null;
            }
        }

        void OnDisable()
        {
            StopRumble(); // 止め忘れると、ゲームを止めても振動し続けてしまう
        }
    }
}
