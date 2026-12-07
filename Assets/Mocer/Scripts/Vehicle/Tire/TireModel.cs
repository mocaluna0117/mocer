using UnityEngine;

namespace Mocer.Vehicle
{
    /// <summary>
    /// タイヤが路面に出す力を計算する、このゲームの物理の中心。
    ///
    /// 入力: 荷重・スリップ率・スリップ角・状況（路面/濡れ/摩耗/温度）
    /// 出力: 前後方向の力 fx と 横方向の力 fy
    ///
    /// 用語:
    ///  ・スリップ率 κ … タイヤの回転が路面より何割速い(+)／遅い(-)か。加速で+、ブレーキで-。
    ///  ・スリップ角 α … タイヤの向きと実際に進んでいる向きのズレ。これが横力を生む。
    ///  ・Magic Formula … 実車のタイヤ計測データによく合うことで有名な曲線の式（Pacejka式）。
    ///     「滑りが増えると力が増え、あるところで最大になり、それ以上滑ると少し落ちる」形を作る。
    ///  ・摩擦円 … 前後と横の力は合計で限界が決まる、という考え方。
    ///     加速で前後に力を使い切ると横に踏ん張れなくなる（＝パワースライド）。
    ///
    /// MonoBehaviour ではない純粋な計算なので、テストから直接呼んで検証できる。
    /// </summary>
    public static class TireModel
    {
        /// <summary>
        /// タイヤの力を計算する。
        /// </summary>
        /// <param name="p">タイヤの性質</param>
        /// <param name="load">タイヤにかかる荷重 [N]</param>
        /// <param name="slipRatio">スリップ率 κ（+で駆動、-で制動）</param>
        /// <param name="tanSlipAngle">スリップ角の tan（= 横すべり速度 ÷ 前進速度）。右へ滑っていると+</param>
        /// <param name="c">路面・濡れ・摩耗・温度</param>
        /// <param name="fx">前後力 [N]（+で車を前へ押す）</param>
        /// <param name="fy">横力 [N]（+でタイヤの右方向。滑りを打ち消す向きに出る）</param>
        public static void Evaluate(TireParams p, float load, float slipRatio, float tanSlipAngle,
                                    in TireConditions c, out float fx, out float fy)
        {
            fx = 0f;
            fy = 0f;
            if (load <= 0f) return; // 浮いているタイヤは力を出せない

            // --- 1. その状況での摩擦係数を決める -------------------------------
            float grip = GripMultiplier(p, load, c);
            float muLong = p.peakFrictionLong * grip;
            float muLat = p.peakFrictionLat * grip;

            // --- 2. キャンバースラスト -----------------------------------------
            // 傾いたタイヤは、傾いた側へ転がろうとする（コインを傾けて転がすと曲がるのと同じ）。
            // これを「滑り角が少しずれた」ものとして扱う。右へ傾いていれば右向きの力が出る。
            float camberRad = c.camberDeg * Mathf.Deg2Rad;
            float tanAlpha = tanSlipAngle - p.camberThrust * camberRad;

            // --- 3. 滑り量を「最大グリップになる滑り量 = 1」に正規化する ----------
            // こうすると前後と横を同じ物差しで合成できる（摩擦円の考え方）。
            float sx = slipRatio / Mathf.Max(p.peakSlipRatio, 1e-4f);
            float sy = tanAlpha / Mathf.Tan(Mathf.Max(p.peakSlipAngleDeg, 0.5f) * Mathf.Deg2Rad);
            float rho = Mathf.Sqrt(sx * sx + sy * sy); // 合成した滑り量
            if (rho < 1e-6f) return;

            // --- 4. キャンバーによる横グリップの増減 ------------------------------
            // 力を出す方向（=曲がる方向）へ少し傾いていると接地が良くなりグリップが増える。
            // 逆へ傾く、または傾きすぎると減る。
            float forceSign = sy > 0f ? -1f : 1f;            // 横力の向き（右が+）
            float leanTowardForce = c.camberDeg * forceSign; // 力の向きへ傾いている角度 [度]
            muLat *= CamberGripFactor(p, leanTowardForce);

            // --- 5. Magic Formula で「滑り量 → 力の割合(0〜1)」を求める -----------
            float f = NormalizedForce(rho, SlideRatio(p, c));

            // --- 5b. 大きく空転しているときは、さらに力を落とす（2026-12-07） --------
            // 前後にも横にも同じだけ落とす（熱くなったゴムは、どの向きにも同じように滑りやすくなると考えた。Claude の推測）。
            // 前後だけに効かせる形も試したが、ゼロヨンのタイムも、低速で全開のまま円を描いたときのスピンも同じだった（2026-12-07）
            f *= SpinLossFactor(p, slipRatio);

            // --- 6. 力を前後と横に振り分ける（滑っている向きの逆に出る） -----------
            fx = muLong * load * f * (sx / rho);
            fy = -muLat * load * f * (sy / rho);
        }

        /// <summary>
        /// キャンバーによる横グリップの倍率。lean は「力を出す方向へ傾いている角度 [度]」。
        /// 3度前後で最大（約+2%）、逆へ傾くと下がる。
        /// </summary>
        public static float CamberGripFactor(TireParams p, float lean)
        {
            return Mathf.Clamp(1f + p.camberGripGain * lean - p.camberGripLoss * lean * lean, 0.7f, 1.05f);
        }

        /// <summary>
        /// 駆動で大きく空転しているとき（タイヤが路面の何倍もの速さで回っているとき）の、力の倍率（1 = 落ちない）。
        ///
        /// ユーザーの言葉（2026-12-07）: 大きく空転したときのタイヤの力を落とす変更は「作ってください」。
        /// それまでは、どれだけ空転しても、滑っているときの力（slideGripRatio、いちばん力が出るときの 8 割強）のまま落ちなかったので、
        /// ゼロヨンで回転を上げすぎて大きく空転しても遅くならず、発進の回転を選ぶ腕の差が出なかった
        /// （docs/drag-race.md の 5 節の手の「2」）。
        ///
        /// 考え方（Claude の推測。本物のデータで確かめたものではない）: 止まった所や遅い速さで空回りすると、タイヤは同じ所の路面を
        /// 何度もこする。ゴムと路面が熱くなって、すべりやすくなると考えた（バーンアウトで煙が出るとき）。
        /// 速く走っているドリフトは、いつも新しい路面に乗るので起きにくいと考え、「路面 1m あたりにこする量」に比例する
        /// スリップ率で決める。
        /// ドリフト中の後輪のスリップ率は、ほとんどが 1.5 より小さい（ユーザーの走りの記録で 99% 以上、2026-12-07）ので、
        /// spinLossStartRatio（1.5）から落とし始め、spinLossFullRatio（4）でいちばん大きく落とす（spinGripLoss = 35%）。
        /// 落とす量は、ゼロヨンで「回転を上げすぎた発進が遅くなる」ように、テストで測って決めた（本物のタイヤのデータから決めた値ではない）。
        /// ブレーキの向き（スリップ率がマイナス。ロックしても -1 まで）には効かない。
        /// </summary>
        public static float SpinLossFactor(TireParams p, float slipRatio)
        {
            if (p.spinGripLoss <= 0f || slipRatio <= p.spinLossStartRatio) return 1f;
            float full = Mathf.Max(p.spinLossFullRatio, p.spinLossStartRatio + 0.01f);
            float t = Mathf.InverseLerp(p.spinLossStartRatio, full, slipRatio);
            return 1f - p.spinGripLoss * Mathf.SmoothStep(0f, 1f, t);
        }

        /// <summary>
        /// 正規化した Magic Formula。rho=1 でちょうど最大値1になり、
        /// rho が大きくなると slideRatio に近づいていく。
        /// </summary>
        public static float NormalizedForce(float rho, float slideRatio)
        {
            // C は曲線の形。完全に滑ったときの値が sin(C·π/2) = slideRatio になるように決める。
            float s = Mathf.Clamp(slideRatio, 0.5f, 0.98f);
            float shapeC = 2f - (2f / Mathf.PI) * Mathf.Asin(s);
            // B は立ち上がりの鋭さ。rho=1 で頂点が来るように決める。
            float stiffB = Mathf.Tan(Mathf.PI / (2f * shapeC));
            return Mathf.Sin(shapeC * Mathf.Atan(stiffB * rho));
        }

        /// <summary>
        /// 荷重・路面・濡れ・摩耗・温度をまとめたグリップ倍率。
        /// </summary>
        public static float GripMultiplier(TireParams p, float load, in TireConditions c)
        {
            // 荷重感度: 荷重が増えるほど摩擦係数は少し下がる（実車のタイヤの性質）。
            // これがあるので、荷重移動が大きい側の車軸はグリップの合計が減る。
            float loadRatio = load / Mathf.Max(p.referenceLoad, 1f);
            float loadFactor = Mathf.Clamp(1f - p.loadSensitivity * (loadRatio - 1f), 0.6f, 1.15f);

            // 濡れ: 摩耗して溝が減っているほど、濡れた路面で大きくグリップを失う。
            float wear = Mathf.Clamp01(c.wear);
            float wetPenalty = (1f - p.wetGripFactor) * (1f + 0.8f * wear);
            float wetFactor = Mathf.Clamp(1f - Mathf.Clamp01(c.wetness) * wetPenalty, 0.2f, 1f);

            float wearFactor = WearGripFactor(p, wear);

            float tempFactor = TemperatureGripFactor(p, c.temperature);

            // ハイドロプレーニング: タイヤが水に浮くと、ほとんど力を出せなくなる
            float hydroFactor = 1f - 0.85f * Mathf.Clamp01(c.hydroplaning);

            float surface = c.surfaceGrip <= 0f ? 1f : c.surfaceGrip;
            return loadFactor * wetFactor * wearFactor * tempFactor * hydroFactor * surface;
        }

        /// <summary>
        /// ハイドロプレーニングの度合い 0〜1。
        /// タイヤは溝から水を逃がしながら走るが、速すぎたり水が深すぎたりすると逃がしきれず、
        /// 水の膜の上に浮いてしまう。そうなるとハンドルもブレーキもほとんど効かない。
        ///  ・速いほど起きやすい（ある速度を超えると急に浮く）
        ///  ・水が深いほど、低い速度で起きる（0.3mm未満の濡れた路面では起きない）
        ///  ・溝が減ったタイヤほど、低い速度で起きる
        /// </summary>
        /// <param name="p">タイヤの性質</param>
        /// <param name="speed">タイヤが転がる速さ [m/s]</param>
        /// <param name="waterDepthMm">水の深さ [mm]</param>
        /// <param name="wear">摩耗 0〜1</param>
        public static float HydroplaningAmount(TireParams p, float speed, float waterDepthMm, float wear)
        {
            if (waterDepthMm <= 0.3f) return 0f;
            float tread = Mathf.Lerp(1f, 0.6f, Mathf.Clamp01(wear));                     // 溝の残り具合による倍率
            float depth = Mathf.Lerp(1.6f, 1f, Mathf.InverseLerp(0.5f, 3f, waterDepthMm))  // 浅い水ほど起きにくい
                        * Mathf.Lerp(1f, 0.85f, Mathf.InverseLerp(3f, 8f, waterDepthMm));  // 深い水たまりではさらに低い速度で
            float criticalSpeed = p.hydroplaningSpeedKmh / 3.6f * tread * depth;
            float amount = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.85f * criticalSpeed, 1.2f * criticalSpeed, Mathf.Abs(speed)));
            return amount * Mathf.InverseLerp(0.3f, 0.8f, waterDepthMm);
        }

        /// <summary>
        /// 摩耗によるグリップ倍率。8割減るまではゆるやかに下がり、残り2割で急に落ちる
        /// （溝が無くなり、ゴムの下の層が出てくるイメージ）。
        /// </summary>
        public static float WearGripFactor(TireParams p, float wear)
        {
            return Mathf.Lerp(1f, p.wornGripFactor, WearProgress(wear));
        }

        /// <summary>
        /// 摩耗が性能に与える影響の度合い 0〜1。8割減るまではゆるやかに増え、残り2割で急に増える。
        /// グリップの低下と、滑ったあとの落ち込みの両方に使う。
        /// </summary>
        public static float WearProgress(float wear)
        {
            wear = Mathf.Clamp01(wear);
            return 0.6f * wear * wear + 0.4f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.8f, 1f, wear));
        }

        /// <summary>
        /// いまの滑りが「いちばんグリップする滑り」の何倍か（前後の滑り率と横すべり角を合わせたもの）。
        /// タイヤは、限界までは路面をつかんだまま、ゴムがよじれて少しずつ遅れて（ずれて）転がっている。
        /// 1 を大きく超えると、ゴムが路面をこすって本当に滑っている。
        /// </summary>
        public static float SlipToPeak(TireParams p, float slipRatio, float slipAngleRad)
        {
            float lat = Mathf.Abs(Mathf.Tan(slipAngleRad)) / Mathf.Tan(Mathf.Max(p.peakSlipAngleDeg, 0.5f) * Mathf.Deg2Rad);
            float lon = Mathf.Abs(slipRatio) / Mathf.Max(p.peakSlipRatio, 0.01f);
            return Mathf.Sqrt(lat * lat + lon * lon);
        }

        /// <summary>
        /// ゴムが本当に路面をこすっている度合い 0〜1（煙とタイヤの跡に使う）。限界の 1.2 倍までは 0、2.5 倍で 1。
        /// ABS のブレーキは限界のすぐ上（1〜1.3 倍）を行き来するので、ほとんど出ない。
        /// ロック・空転・ドリフト（何倍も超える）では 1。
        /// （以前は「こすれる速さ」だけで決めていて、速いときは ABS のブレーキでも煙と跡が出て、ロックしたように見えた）
        /// </summary>
        public static float SlidingShare(float slipToPeak)
        {
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(SlideStart, SlideFull, slipToPeak));
        }

        /// <summary>本当に滑り始めたとみなす滑り（限界の何倍か）。タイヤの表示の「赤」もここから。</summary>
        public const float SlideStart = 1.2f;
        const float SlideFull = 2.5f;

        /// <summary>
        /// タイヤが鳴く度合い 0〜1（音に使う）。本物のタイヤは、限界の少し手前から鳴き始める。
        /// 限界の 0.6 倍から鳴き始め、1.4 倍で目いっぱい。ABS のブレーキでは、行き来に合わせて軽く鳴く。
        /// </summary>
        public static float SquealShare(float slipToPeak)
        {
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 1.4f, slipToPeak));
        }

        /// <summary>
        /// 温度によるグリップ倍率。適温で1、冷えすぎ・熱すぎの両方で下がる。
        /// 冷えている側はゆるやかに、熱すぎる側（熱ダレ）は急に下がる。
        /// </summary>
        public static float TemperatureGripFactor(TireParams p, float temperature)
        {
            float window = temperature < p.optimalTemperature ? p.coldTemperatureWindow : p.temperatureWindow;
            float d = (temperature - p.optimalTemperature) / Mathf.Max(window, 1f);
            return Mathf.Clamp(1f - 0.12f * d * d, 0.7f, 1f);
        }

        /// <summary>
        /// 「滑りきったときのグリップ ÷ 最大グリップ」。
        /// 摩耗や濡れが進むと下がり、限界を超えた瞬間の落ち込みが急になる（唐突に滑る）。
        /// </summary>
        public static float SlideRatio(TireParams p, in TireConditions c)
        {
            float wet = Mathf.Clamp01(c.wetness);
            return p.slideGripRatio * (1f - 0.15f * WearProgress(c.wear)) * (1f - 0.08f * wet);
        }
    }
}
