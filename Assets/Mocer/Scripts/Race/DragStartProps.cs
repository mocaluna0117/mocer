using UnityEngine;

namespace Mocer.Race
{
    /// <summary>
    /// ゼロヨンのスタートの合図を、コースの上に置いた物で見せる（2026-12-03、ユーザーの希望）。
    ///  ・信号の柱（クリスマスツリー）: 2 つの車線の間に立つ柱。車線ごとに、上から
    ///    「並ぶ準備（プリステージ）」「並んだ（ステージ）」の小さなランプ 2 つ、黄色 3 つ、緑、赤（フライング）が縦に並ぶ
    ///  ・振り下ろす人（スターター）: 車線の間に立ち、両手に光る棒を持って、上に構えてから一気に振り下ろす。
    ///    服の違う人の候補をシーンに置いておき、勝負を始めるたびに（コースに入ったとき・Enter でやり直したとき）ランダムに 1 人だけ出す（2026-12-06 から）
    /// 形はシーンを作るエディタスクリプト（DragPropsBuilder）が作り、ここは見た目を毎フレーム切り替えるだけ。
    /// 時間は勝負の判定と同じ DragRace の時計（SignalClock）で動かすので、見た目と判定がずれない。
    /// 当たり判定はない（車がぶつかって止まることはない。センターラインを越えた時点で負けになる）。
    /// </summary>
    public class DragStartProps : MonoBehaviour
    {
        public DragRace race;

        [Header("信号の柱")]
        public GameObject tree;
        [Tooltip("左の車線のランプ（上から: 並ぶ準備・並んだ・黄1・黄2・黄3・緑・赤）")]
        public Renderer[] leftLamps;
        [Tooltip("右の車線のランプ（並びは左と同じ）")]
        public Renderer[] rightLamps;

        [Header("振り下ろす人")]
        public GameObject flagger;
        [Tooltip("手に持った光る棒")]
        public Renderer[] sticks;

        /// <summary>
        /// 振り下ろす人の候補 1 人分（2026-12-06 から。ユーザーの希望「バリエーションを出す感じでランダムに」）。
        /// 服の違う人を何人かシーンに置いておき、勝負を始めるたびに 1 人だけ出す。
        /// 「[System.Serializable]」を付けると、Unity がこのまとまりをシーンに保存できる。
        /// </summary>
        [System.Serializable]
        public class Starter
        {
            [Tooltip("この人のモデル（選ばれた人だけ出す）")]
            public GameObject model;
            public Transform leftClavicle, rightClavicle, leftUpperArm, rightUpperArm, leftForearm, rightForearm, leftHand, rightHand, spine;
            [Tooltip("骨の元の姿勢（並びは下の restPose と同じ）")]
            public Quaternion[] restPose;
            [Tooltip("この人の手に持たせた光る棒")]
            public Renderer[] sticks;
        }

        [Header("振り下ろす人の候補（2026-12-06 から）")]
        [Tooltip("勝負を始めるたびに、ここからランダムに 1 人選ぶ（空なら、下の骨をそのまま使う）")]
        public Starter[] starters;

        /// <summary>いま出している候補の番号（候補が無い古いシーンでは -1）。</summary>
        public int StarterIndex { get; private set; } = -1;

        [Header("振り下ろす人（いま動かしている人の骨。候補から選ぶと、ここに入る）")]
        [Tooltip("左右の鎖骨（腕を高く上げるとき、肩も少し上がる）")]
        public Transform leftClavicle, rightClavicle;
        [Tooltip("左右の上腕（肩から肘）。ここを回して腕を上げ下げする")]
        public Transform leftUpperArm, rightUpperArm;
        [Tooltip("左右の前腕（肘から手首）。肘をまっすぐ伸ばす")]
        public Transform leftForearm, rightForearm;
        [Tooltip("左右の手（光る棒を持たせる位置）")]
        public Transform leftHand, rightHand;
        [Tooltip("背骨（振り下ろすときに、少し前へかがむ）")]
        public Transform spine;
        [Tooltip("上の骨の、元の姿勢（シーンを作るときに保存する。毎フレーム、ここから動かす）")]
        public Quaternion[] restPose;

        [Header("振り下ろす人（仮の姿。シーンを作り直すまで残っている古い形）")]
        [Tooltip("左右の肩（ここを回して腕を上げ下げする）")]
        public Transform leftShoulder, rightShoulder;
        [Tooltip("体（振り下ろすときに少しかがむ）")]
        public Transform body;

        [Header("材料（光っていない・光っている）")]
        public Material lampOff;
        public Material stageOn, amberOn, greenOn, redOn;
        public Material stickOff, stickReady;

        /// <summary>腕の角度 [度]（真下から外へ）。下ろしているとき・真上に構えたとき。</summary>
        public const float ArmDown = 12f, ArmUp = 160f;

        /// <summary>振り下ろしたあとに前へかがむ角度 [度] と、かがんで戻るまでの時間 [秒]。</summary>
        const float BowAngle = 14f, BowTime = 0.6f;

        /// <summary>腕を高く上げたとき、鎖骨（肩）も一緒に上げる割合（腕だけ回すと、肩の形がつぶれやすい）。</summary>
        const float ClavicleShare = 0.22f;

        /// <summary>光る棒の長さ [m]。</summary>
        public const float StickLength = 0.44f;

        // ランプの並び（leftLamps / rightLamps の番号）
        public const int PreStage = 0, Stage = 1, Amber1 = 2, Green = 5, Red = 6, LampCount = 7;

        Vector3 bodyRest;
        bool bodyRestKnown;

        /// <summary>いま光っているか（テスト用）。</summary>
        public bool IsLit(bool leftLane, int lamp)
        {
            Renderer[] lamps = leftLane ? leftLamps : rightLamps;
            return lamps != null && lamp < lamps.Length && lamps[lamp] != null && lamps[lamp].sharedMaterial != lampOff;
        }

        /// <summary>人の 3D モデルの骨がそろっているか（無ければ、古い仮の姿の肩を回す）。</summary>
        public bool HasModel => leftUpperArm != null && rightUpperArm != null && leftForearm != null && rightForearm != null
                                && leftHand != null && rightHand != null;

        /// <summary>
        /// 腕の角度 [度]（テスト用。真下から外へ）。人の 3D モデルのときは、実際の骨の位置（肩から手首への向き）から測る。
        /// </summary>
        public float ArmAngle
        {
            get
            {
                if (HasModel && flagger != null)
                    return Vector3.Angle(-flagger.transform.up, leftHand.position - leftUpperArm.position);
                return leftShoulder != null ? Mathf.Abs(Mathf.DeltaAngle(0f, leftShoulder.localEulerAngles.z)) : 0f;
            }
        }

        /// <summary>動かす骨の並び（restPose と同じ順）。</summary>
        Transform[] PoseBones => new[] { leftClavicle, rightClavicle, leftUpperArm, rightUpperArm, leftForearm, rightForearm, spine };

        /// <summary>
        /// いまの骨の向きを「元の姿勢」として保存する（シーンを作るエディタスクリプトが、腕を動かす前に呼ぶ）。
        /// 候補から選んでいるときは、その候補の方にも保存する。
        /// </summary>
        public void CaptureRestPose()
        {
            Transform[] bones = PoseBones;
            restPose = new Quaternion[bones.Length];
            for (int i = 0; i < bones.Length; i++) restPose[i] = bones[i] != null ? bones[i].localRotation : Quaternion.identity;
            if (starters != null && StarterIndex >= 0 && StarterIndex < starters.Length) starters[StarterIndex].restPose = restPose;
        }

        /// <summary>
        /// 人を選ぶ乱数。Unity の乱数（UnityEngine.Random）は、ほかの所が決まった順で使っていることがあるので、別の乱数を使う。
        /// 1 つだけ作って使い回す（続けて作ると、同じ時刻から同じ並びの乱数になることがある）。
        /// </summary>
        static readonly System.Random picker = new System.Random();

        /// <summary>人を選んだときの勝負の番号（DragRace.MatchNumber）。変わったら、新しい勝負なので選び直す。</summary>
        int pickedForMatch = -1;

        void Awake() => PickStarter();

        /// <summary>候補から 1 人をランダムに選んで出す（候補が無い古いシーンでは何もしない）。</summary>
        public void PickStarter()
        {
            if (starters == null || starters.Length == 0) return;
            // ストーリーでは、合図を出す人が決まっている（2 章の埠頭は七瀬 灯。3D の灯ができるまでは、候補の 1 人が代わりに出る）
            if (race != null && race.storyMode && race.storyStarter >= 0 && race.storyStarter < starters.Length) UseStarter(race.storyStarter);
            else UseStarter(picker.Next(starters.Length));
        }

        /// <summary>
        /// 候補の index 番目の人を出し、ほかの人を隠す。動かす骨・光る棒も、その人のものに切り替える
        /// （シーンを作るエディタスクリプトや、テストからも呼ぶ）。
        /// </summary>
        public void UseStarter(int index)
        {
            if (starters == null || index < 0 || index >= starters.Length) return;
            for (int i = 0; i < starters.Length; i++)
                if (starters[i].model != null) starters[i].model.SetActive(i == index);
            Starter s = starters[index];
            leftClavicle = s.leftClavicle;
            rightClavicle = s.rightClavicle;
            leftUpperArm = s.leftUpperArm;
            rightUpperArm = s.rightUpperArm;
            leftForearm = s.leftForearm;
            rightForearm = s.rightForearm;
            leftHand = s.leftHand;
            rightHand = s.rightHand;
            spine = s.spine;
            restPose = s.restPose;
            sticks = s.sticks;
            StarterIndex = index;
            pickedForMatch = race != null ? race.MatchNumber : -1;
        }

        void LateUpdate() => Refresh();

        /// <summary>見た目を、いまの勝負の状態に合わせる（テストから撮影の前にも呼ぶ）。</summary>
        public void Refresh()
        {
            if (race == null || race.Signal == null) return;
            // 新しい勝負が始まったら（Enter のやり直しも）、振り下ろす人を選び直す。
            // 3 本勝負の途中（1 本ごと）では替えない（同じ勝負の間は、同じ人が合図をする）
            if (race.MatchNumber != pickedForMatch) PickStarter();
            DragStartSignal s = race.Signal;
            DragRace.Phase state = race.State;
            if (tree != null) tree.SetActive(s.kind == DragSignalKind.Tree);
            if (flagger != null) flagger.SetActive(s.kind == DragSignalKind.Flagger);

            // 合図の手順の時計（並んでいる間は -1）。勝負が終わったあとも、その本の合図のままにしておく
            float t = state == DragRace.Phase.Staging ? -1f : race.SignalClock;
            bool go = t >= 0f && s.IsGo(t);
            // 車線ごとのフライング（左の車線がプレイヤーかどうかは、本ごとに入れ替わる）
            bool leftJumped = (race.PlayerOnLeft ? race.PlayerRun : race.OpponentRun).foul == DragFoul.JumpStart;
            bool rightJumped = (race.PlayerOnLeft ? race.OpponentRun : race.PlayerRun).foul == DragFoul.JumpStart;
            // 結果を見せ終わって次の本へ移る前（車が止まるまで）も、ランプはそのままにする（本物も、次の組が並ぶまで消えない）

            if (s.kind == DragSignalKind.Tree)
            {
                int ambers = t < 0f ? 0 : s.AmbersLit(t);
                SetTree(leftLamps, t, ambers, go, leftJumped);
                SetTree(rightLamps, t, ambers, go, rightJumped);
            }
            else
            {
                float arms = t < 0f ? 0f : s.FlaggerArms(t);
                float angle = Mathf.Lerp(ArmDown, ArmUp, arms);
                Pose(angle, go ? t - s.goTime : -1f);
                // 光る棒: 並んでいる間は消えている → 構えている間は白 → 振り下ろした瞬間に緑（フライングがあれば赤）
                bool anyJump = leftJumped || rightJumped;
                Material stick = t < 0f ? stickOff : anyJump ? redOn : go ? greenOn : stickReady;
                if (sticks != null)
                    foreach (Renderer r in sticks)
                        if (r != null && r.sharedMaterial != stick) r.sharedMaterial = stick;
            }
        }

        /// <summary>振り下ろす人の姿勢を決める（テストや、見た目を確かめる撮影からも呼ぶ）。</summary>
        /// <param name="angle">腕の角度 [度]（真下から外へ）</param>
        /// <param name="sinceGo">合図からの時間 [秒]（合図の前は負）</param>
        public void Pose(float angle, float sinceGo)
        {
            if (HasModel && flagger != null) PoseModel(angle, sinceGo);
            else PoseBoxFigure(angle, sinceGo);
        }

        /// <summary>
        /// 人の 3D モデルの姿勢を決める。毎フレーム「元の姿勢」に戻してから、
        /// 背骨 → 鎖骨 → 肘 → 上腕 の順に回す（前のフレームの回転が積み重なって、ずれていかないように）。
        /// 骨の向き（ローカルの軸）はモデルの作り方しだいでわかりにくいので、
        /// 「いまの腕の向き」から「なりたい腕の向き」への回転（FromToRotation）を、世界の向きで足していく。
        /// </summary>
        /// <param name="angle">腕の角度 [度]（真下から外へ）</param>
        /// <param name="sinceGo">合図からの時間 [秒]（合図の前は負）</param>
        void PoseModel(float angle, float sinceGo)
        {
            Transform root = flagger.transform;
            Transform[] bones = PoseBones;
            if (restPose != null && restPose.Length == bones.Length)
                for (int i = 0; i < bones.Length; i++)
                    if (bones[i] != null) bones[i].localRotation = restPose[i];

            // 振り下ろした直後は、背骨を少し前へ倒してかがむ（すぐにかがみ、ゆっくり戻る）。
            // 体全体を下げると足が地面に沈むので、腰から上だけを曲げる
            if (spine != null && sinceGo >= 0f && sinceGo < BowTime)
            {
                float bow = BowAngle * Mathf.Sin(Mathf.PI * Mathf.Sqrt(sinceGo / BowTime));
                // 人の右の軸のまわりに回すと、上が前（車の方）へ倒れる
                spine.rotation = Quaternion.AngleAxis(bow, root.right) * spine.rotation;
            }

            // 光る棒は手の骨の子（握りこぶしの中）に付けてあるので、腕と一緒に動く
            PoseArm(root, -1f, angle, leftClavicle, leftUpperArm, leftForearm, leftHand);
            PoseArm(root, 1f, angle, rightClavicle, rightUpperArm, rightForearm, rightHand);
        }

        /// <param name="side">人から見て左（-1）・右（+1）</param>
        static void PoseArm(Transform root, float side, float angle,
                            Transform clavicle, Transform upper, Transform fore, Transform hand)
        {
            // 鎖骨: 腕が水平（90 度）より上に行くほど、肩も少し上げる（人の右の腕なら、前後の軸のまわりに正の向き）
            if (clavicle != null)
            {
                float lift = Mathf.Max(0f, angle - 90f) * ClavicleShare;
                clavicle.rotation = Quaternion.AngleAxis(side * lift, root.forward) * clavicle.rotation;
            }
            // 肘をまっすぐ伸ばす（元の姿勢では少し曲がっている）: 前腕の向きを、上腕の向きにそろえる
            Vector3 upperDir = fore.position - upper.position;
            Vector3 foreDir = hand.position - fore.position;
            fore.rotation = Quaternion.FromToRotation(foreDir, upperDir) * fore.rotation;
            // 上腕: 肩から手首への向きを、なりたい向き（体の前後の軸のまわりに、真下から外へ angle 度）に合わせる
            float a = angle * Mathf.Deg2Rad;
            Vector3 target = root.TransformDirection(new Vector3(side * Mathf.Sin(a), -Mathf.Cos(a), 0f));
            upper.rotation = Quaternion.FromToRotation(hand.position - upper.position, target) * upper.rotation;
        }

        /// <summary>古い仮の姿（箱や円柱を組み合わせた人）。シーンを作り直すまでは、こちらが残っている。</summary>
        void PoseBoxFigure(float angle, float sinceGo)
        {
            // 腕は、肩から真下に垂れた形で作ってある。体の前後の軸（Z）のまわりに、外へ回して上げる
            if (leftShoulder != null) leftShoulder.localRotation = Quaternion.Euler(0f, 0f, -angle);
            if (rightShoulder != null) rightShoulder.localRotation = Quaternion.Euler(0f, 0f, angle);
            // 振り下ろした直後は、少しかがむ（勢いよく振り下ろした感じ）
            if (body != null)
            {
                if (!bodyRestKnown) { bodyRest = body.localPosition; bodyRestKnown = true; }
                float dip = sinceGo >= 0f ? Mathf.Clamp01(1f - sinceGo / BowTime) : 0f;
                body.localPosition = bodyRest + Vector3.down * (0.06f * Mathf.Sin(dip * Mathf.PI * 0.5f));
            }
        }

        /// <summary>1 つの車線のランプ。</summary>
        void SetTree(Renderer[] lamps, float t, int ambers, bool go, bool jumped)
        {
            if (lamps == null || lamps.Length < LampCount) return;
            // 並ぶ準備・並んだ: 車が並んだら点く（このゲームでは、並べる所まで自動）
            Set(lamps[PreStage], stageOn);
            Set(lamps[Stage], t >= 0f ? stageOn : lampOff);
            for (int i = 0; i < 3; i++) Set(lamps[Amber1 + i], i < ambers ? amberOn : lampOff);
            Set(lamps[Green], go && !jumped ? greenOn : lampOff);
            Set(lamps[Red], jumped ? redOn : lampOff);
        }

        static void Set(Renderer r, Material m)
        {
            if (r != null && r.sharedMaterial != m) r.sharedMaterial = m;
        }
    }
}
