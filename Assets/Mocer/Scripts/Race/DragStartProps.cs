using UnityEngine;

namespace Mocer.Race
{
    /// <summary>
    /// ゼロヨンのスタートの合図を、コースの上に置いた物で見せる（2026-12-03、ユーザーの希望）。
    ///  ・信号の柱（クリスマスツリー）: 2 つの車線の間に立つ柱。車線ごとに、上から
    ///    「並ぶ準備（プリステージ）」「並んだ（ステージ）」の小さなランプ 2 つ、黄色 3 つ、緑、赤（フライング）が縦に並ぶ
    ///  ・振り下ろす人（スターター）: 車線の間に立ち、両手に光る棒を持って、上に構えてから一気に振り下ろす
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
        [Tooltip("左右の肩（ここを回して腕を上げ下げする）")]
        public Transform leftShoulder, rightShoulder;
        [Tooltip("手に持った光る棒")]
        public Renderer[] sticks;
        [Tooltip("体（振り下ろすときに少しかがむ）")]
        public Transform body;

        [Header("材料（光っていない・光っている）")]
        public Material lampOff;
        public Material stageOn, amberOn, greenOn, redOn;
        public Material stickOff, stickReady;

        /// <summary>腕の角度 [度]（真下から外へ）。下ろしているとき・真上に構えたとき。</summary>
        public const float ArmDown = 12f, ArmUp = 160f;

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

        /// <summary>腕の角度 [度]（テスト用。真下から外へ）。</summary>
        public float ArmAngle => leftShoulder != null ? Mathf.Abs(Mathf.DeltaAngle(0f, leftShoulder.localEulerAngles.z)) : 0f;

        void LateUpdate() => Refresh();

        /// <summary>見た目を、いまの勝負の状態に合わせる（テストから撮影の前にも呼ぶ）。</summary>
        public void Refresh()
        {
            if (race == null || race.Signal == null) return;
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
                // 腕は、肩から真下に垂れた形で作ってある。体の前後の軸（Z）のまわりに、外へ回して上げる
                if (leftShoulder != null) leftShoulder.localRotation = Quaternion.Euler(0f, 0f, -angle);
                if (rightShoulder != null) rightShoulder.localRotation = Quaternion.Euler(0f, 0f, angle);
                // 振り下ろした直後は、少しかがむ（勢いよく振り下ろした感じ）
                if (body != null)
                {
                    if (!bodyRestKnown) { bodyRest = body.localPosition; bodyRestKnown = true; }
                    float dip = go ? Mathf.Clamp01(1f - (t - s.goTime) / 0.6f) : 0f;
                    body.localPosition = bodyRest + Vector3.down * (0.06f * Mathf.Sin(dip * Mathf.PI * 0.5f));
                }
                // 光る棒: 並んでいる間は消えている → 構えている間は白 → 振り下ろした瞬間に緑（フライングがあれば赤）
                bool anyJump = leftJumped || rightJumped;
                Material stick = t < 0f ? stickOff : anyJump ? redOn : go ? greenOn : stickReady;
                if (sticks != null)
                    foreach (Renderer r in sticks)
                        if (r != null && r.sharedMaterial != stick) r.sharedMaterial = stick;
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
