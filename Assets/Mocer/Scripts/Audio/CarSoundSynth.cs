using System;

namespace Mocer.Audio
{
    /// <summary>
    /// 車の音をその場で合成する（録音した音を使わない）。Unity に依存しない純粋な計算なので、自動テストで確かめられる。
    ///
    ///  - エンジン: 回転数から「1秒に何回爆発するか」を求め、その高さの音と倍音を重ねる。アクセルを踏むほど、ひずませて荒い音にする
    ///  - ターボ: 過給の強さに応じて高い「ヒューン」という音。アクセルを急に離すと「プシュッ」（ブローオフ）
    ///  - スキール: タイヤが滑ると、ノイズを狭い音域だけ通して「キーッ」という音にする
    ///  - 風切り音: 速いほど大きくなる低いノイズ
    ///  - 衝突: 壁にぶつかったときの「ドンッ」という短い音
    ///
    /// 値（回転数など）はゲームの処理から書き込み、音の処理（別のスレッド）が読む。
    /// 急に値が変わると「プチッ」と鳴るので、1サンプルごとに少しずつ目標へ近づける。
    /// </summary>
    public class CarSoundSynth
    {
        public readonly int SampleRate;

        // ---- ゲーム側から書き込む値 ----
        /// <summary>エンジン回転数 [rpm]。</summary>
        public volatile float rpm = 900f;
        /// <summary>アクセルの踏み具合 0〜1（音の荒さと大きさ）。</summary>
        public volatile float load;
        /// <summary>ターボの過給 0〜1。</summary>
        public volatile float boost;
        /// <summary>ターボ車か。</summary>
        public volatile bool turbo;
        /// <summary>タイヤのスキール 0〜1。</summary>
        public volatile float squeal;
        /// <summary>濡れた路面の「シャー」という音 0〜1。</summary>
        public volatile float hiss;
        /// <summary>風切り音 0〜1。</summary>
        public volatile float wind;
        /// <summary>全体の音量 0〜1。</summary>
        public volatile float volume = 1f;
        /// <summary>左右の振り分け -1(左)〜+1(右)。</summary>
        public volatile float pan;
        /// <summary>気筒数（爆発の回数が変わり、音の高さが変わる）。</summary>
        public int cylinders = 4;

        // 2026-12-02 に聞き比べてもらい、「A（高さ1・鳴き1）と B（高さ1.3・鳴き1.6）の中間くらい」に決まった
        /// <summary>スキール音の高さの倍率（大きいほど高い音。変えても音量は変わらない）。</summary>
        public float squealPitch = 1.15f;
        /// <summary>スキール音の中の「キュー」という鳴きの強さ（0なら、こすれる音だけ）。</summary>
        public float squealTone = 1.3f;

        // ---- 音の処理の中だけで使う値 ----
        float rpmS = 900f, loadS, boostS, squealS, hissS, windS, volumeS, panS;
        double phase;          // クランク1回転を 0〜1 とした位置
        double whistlePhase, squealPhase;
        float lastLoadForBlowOff;
        float blowOff;         // ブローオフの残り 0〜1
        volatile float impactRequest;
        float impact;          // 衝突音の残り
        float windLp, impactLp, hissLp;
        // スキール用: 帯域フィルター2つ、ザラつき（揺れ）、高さの揺れ、低い「ゴォー」
        float sqLow1, sqBand1, sqLow2, sqBand2;
        float gritLp1, gritLp2, jitterLp, roarLp1, roarLp2;
        uint noiseState = 0x9E3779B9u;

        /// <summary>音の処理が何サンプル作ったか（テスト用）。</summary>
        public long SamplesRendered { get; private set; }

        public CarSoundSynth(int sampleRate)
        {
            SampleRate = Math.Max(8000, sampleRate);
        }

        /// <summary>壁にぶつかったときに呼ぶ。strength は 0〜1。</summary>
        public void TriggerImpact(float strength)
        {
            if (strength > impactRequest) impactRequest = Clamp01(strength);
        }

        /// <summary>爆発の周波数 [Hz]（4ストロークでは、1回転で 気筒数/2 回爆発する）。</summary>
        public static float FiringFrequency(float rpm, int cylinders) => rpm / 60f * cylinders * 0.5f;

        /// <summary>
        /// 音を作って data に書き込む（左右が交互に並んだ形式）。data に入っていた値は上書きする。
        /// </summary>
        public void Render(float[] data, int channels)
        {
            if (data == null || channels <= 0) return;
            int frames = data.Length / channels;
            float dt = 1f / SampleRate;
            // 値を目標へ近づける速さ（約30ミリ秒で追いつく）
            float k = 1f - (float)Math.Exp(-dt / 0.03f);
            float kFast = 1f - (float)Math.Exp(-dt / 0.008f);

            // ブローオフ: 過給中にアクセルを急に離したら鳴らす（バッファ1回につき1度だけ判定）
            float loadNow = load;
            if (turbo && boostS > 0.45f && lastLoadForBlowOff > 0.6f && loadNow < 0.2f) blowOff = Math.Max(blowOff, boostS);
            lastLoadForBlowOff = loadNow;
            float imp = impactRequest;
            if (imp > 0f) { impact = Math.Max(impact, imp); impactRequest = 0f; }

            float blowDecay = (float)Math.Exp(-dt / 0.18f);
            float impactDecay = (float)Math.Exp(-dt / 0.12f);
            float windA = 1f - (float)Math.Exp(-dt * 2f * Math.PI * 400.0);
            float impactA = 1f - (float)Math.Exp(-dt * 2f * Math.PI * 300.0);
            float hissA = 1f - (float)Math.Exp(-dt * 2f * Math.PI * 2500.0);
            float gritA = 1f - (float)Math.Exp(-dt * 2f * Math.PI * 38.0);    // ザラつきの揺れ（毎秒40回くらい）
            float jitterA = 1f - (float)Math.Exp(-dt * 2f * Math.PI * 14.0);  // 鳴きの高さの細かい揺れ
            float roarHiA = 1f - (float)Math.Exp(-dt * 2f * Math.PI * 380.0); // 「ゴォー」の上の端
            float roarLoA = 1f - (float)Math.Exp(-dt * 2f * Math.PI * 90.0);  // 「ゴォー」の下の端

            for (int i = 0; i < frames; i++)
            {
                rpmS += (Math.Max(0f, rpm) - rpmS) * k;
                loadS += (Clamp01(loadNow) - loadS) * kFast;
                boostS += (Clamp01(boost) - boostS) * k;
                squealS += (Clamp01(squeal) - squealS) * k;
                hissS += (Clamp01(hiss) - hissS) * k;
                windS += (Clamp01(wind) - windS) * k;
                volumeS += (Clamp01(volume) - volumeS) * k;
                panS += (Clamp(pan, -1f, 1f) - panS) * k;

                float noise = Noise();

                // ---- エンジン ----
                float firing = FiringFrequency(rpmS, cylinders);
                float crankHz = rpmS / 60f;
                phase += crankHz * dt;
                if (phase > 1e6) phase -= Math.Floor(phase);
                double p = phase * 2.0 * Math.PI;
                float order = cylinders * 0.5f; // 1回転あたりの爆発の回数
                float e = 0.45f * (float)Math.Sin(p * 0.5)          // 低いうなり（半次）
                        + 1.0f * (float)Math.Sin(p * order)          // 爆発の基本の高さ
                        + (0.35f + 0.4f * loadS) * (float)Math.Sin(p * order * 2.0 + 0.3)
                        + (0.15f + 0.35f * loadS) * (float)Math.Sin(p * order * 3.0 + 1.1)
                        + 0.12f * loadS * (float)Math.Sin(p * order * 5.0 + 2.0);
                // 爆発ごとに強まるノイズ（吸気・排気の荒さ）
                float pulse = 0.5f + 0.5f * (float)Math.Sin(p * order);
                e += noise * pulse * (0.1f + 0.35f * loadS);
                // アクセルを踏むほど強くひずませる
                float drive = 0.8f + 2.2f * loadS;
                e = (float)Math.Tanh(e * drive * 0.5f);
                float rpmLevel = Clamp01(rpmS / 8000f);
                float engineGain = rpmS < 50f ? 0f : (0.15f + 0.15f * loadS + 0.12f * rpmLevel);
                float sample = e * engineGain;

                // ---- ターボ ----
                if (turbo)
                {
                    whistlePhase += (1800.0 + 3200.0 * boostS) * dt;
                    if (whistlePhase > 1e6) whistlePhase -= Math.Floor(whistlePhase);
                    sample += 0.04f * boostS * boostS * (float)Math.Sin(whistlePhase * 2.0 * Math.PI);
                    if (blowOff > 0.001f)
                    {
                        sample += noise * 0.22f * blowOff;
                        blowOff *= blowDecay;
                    }
                }

                // ---- スキール（タイヤが滑る音）----
                // 澄んだ「ピー」という単音にすると甲高く聞こえるので、次の3つを重ねて、ザラついた「ギャー」にする。
                //  1. ノイズを、鳴きの高さとその約2倍の高さのまわりで、やや広めに通す（こすれる音の本体）
                //  2. 高さが細かく揺れる、少しひずんだ鳴き（「キュー」の芯。控えめ）
                //  3. 深いドリフトで、タイヤが路面を削る低い「ゴォー」
                // 全体を、ゴムが路面に「くっついては離れる」ことで生まれる細かい揺れで、ザラつかせる。
                // 軽く滑るときは高め（キュー）、深いドリフトでは低め（ギャー）にする
                if (squealS > 0.001f)
                {
                    float s = squealS;
                    float baseHz = (700f - 270f * s) * Math.Max(0.3f, squealPitch);

                    gritLp1 += (noise - gritLp1) * gritA;
                    gritLp2 += (gritLp1 - gritLp2) * gritA;
                    float grit = Clamp(1f + 40f * gritLp2, 0.15f, 1.9f);

                    float f1 = 2f * (float)Math.Sin(Math.PI * Math.Min(baseHz, SampleRate * 0.2f) / SampleRate);
                    sqLow1 += f1 * sqBand1;
                    sqBand1 += f1 * (noise - sqLow1 - 0.35f * sqBand1);
                    float f2 = 2f * (float)Math.Sin(Math.PI * Math.Min(baseHz * 2.2f, SampleRate * 0.2f) / SampleRate);
                    sqLow2 += f2 * sqBand2;
                    sqBand2 += f2 * (noise - sqLow2 - 0.5f * sqBand2);

                    jitterLp += (noise - jitterLp) * jitterA;
                    squealPhase += baseHz * (1f + 3f * jitterLp) * dt;
                    if (squealPhase > 1e6) squealPhase -= Math.Floor(squealPhase);
                    float tone = (float)Math.Tanh(2.5 * Math.Sin(squealPhase * 2.0 * Math.PI)) * 0.8f;

                    roarLp1 += (noise - roarLp1) * roarHiA;
                    roarLp2 += (noise - roarLp2) * roarLoA;
                    float roar = roarLp1 - roarLp2;

                    // 音量は、作り直す前の音と同じくらいに合わせてある（「うるさくはない」と言われていたため）。
                    // ノイズを絞った音は、高い音ほど通る量が増えて大きくなるので、高さの倍率の平方根で割って、
                    // squealPitch を変えても大きさが変わらないようにする
                    float bandGain = 1f / (float)Math.Sqrt(Math.Max(0.3f, squealPitch));
                    float toneGain = 0.05f * Math.Max(0f, squealTone) * (1f - 0.5f * s);
                    sample += s * grit * (bandGain * (0.32f * Clamp(sqBand1, -4f, 4f) + 0.145f * Clamp(sqBand2, -4f, 4f)) + toneGain * tone)
                              + 0.32f * s * s * roar;
                }

                // ---- 濡れた路面のシャー音 ----
                hissLp += (noise - hissLp) * hissA;
                sample += hissS * 0.18f * (noise - hissLp);

                // ---- 風切り音 ----
                windLp += (noise - windLp) * windA;
                sample += windS * 0.5f * windLp;

                // ---- 衝突 ----
                if (impact > 0.001f)
                {
                    impactLp += (noise - impactLp) * impactA;
                    sample += impact * 1.6f * impactLp;
                    impact *= impactDecay;
                }

                // 全体の音量と、大きくなりすぎたときのやわらかい制限
                sample = (float)Math.Tanh(sample * volumeS * 1.2f) * 0.7f;
                if (float.IsNaN(sample) || float.IsInfinity(sample)) sample = 0f;

                if (channels == 1)
                {
                    data[i] = sample;
                }
                else
                {
                    float left = sample * Math.Min(1f, 1f - panS);
                    float right = sample * Math.Min(1f, 1f + panS);
                    int o = i * channels;
                    data[o] = left;
                    data[o + 1] = right;
                    for (int c = 2; c < channels; c++) data[o + c] = 0f;
                }
            }
            SamplesRendered += frames;
        }

        // xorshift による -1〜1 の白色ノイズ（音の処理のスレッドだけで使う）
        float Noise()
        {
            uint x = noiseState;
            x ^= x << 13; x ^= x >> 17; x ^= x << 5;
            noiseState = x;
            return (x / 2147483648f) - 1f;
        }

        static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
        static float Clamp(float v, float a, float b) => v < a ? a : (v > b ? b : v);
    }
}
