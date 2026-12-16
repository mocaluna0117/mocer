using System;
using System.Collections.Generic;
using UnityEngine;

namespace Mocer.Tracks
{
    public enum TrackKind
    {
        /// <summary>周回するサーキット。</summary>
        Circuit,
        /// <summary>峠道。スタートからゴールまでの1本道。</summary>
        Touge,
        /// <summary>ドラッグレース（ゼロヨン）の直線。2 車線で、真ん中に実線のセンターライン。（セーブ済みの数値が変わらないよう、最後に足す）</summary>
        Drag
    }

    public enum WallStyle
    {
        /// <summary>ガードレール（峠）。</summary>
        Guardrail,
        /// <summary>タイヤバリア（サーキット）。</summary>
        TireBarrier,
        /// <summary>古いコンクリートのブロック（夜の埠頭のゼロヨン。2026-12-16）。形と当たり判定はほかと同じで、見た目だけ違う。</summary>
        ConcreteBlock
    }

    /// <summary>雨のとき水がたまりやすい区間。</summary>
    [Serializable]
    public struct PuddleZone
    {
        [Tooltip("区間の始まり（スタートからの距離 [m]）")] public float from;
        [Tooltip("区間の終わり（スタートからの距離 [m]）")] public float to;
        [Tooltip("水のたまりやすさ。2 なら周りの2倍の深さになる")] public float waterFactor;
    }

    /// <summary>コースの名所の種類。</summary>
    public enum TrackFeatureKind
    {
        /// <summary>トンネル（山の下をくぐる。中は雨が降らず、路面がぬれない）。</summary>
        Tunnel,
        /// <summary>橋（谷をまたぐ。下の地形を掘り下げて、川を流す）。</summary>
        Bridge,
        /// <summary>展望台（ガードレールの外の広場。飾りだけで、車は入れない）。</summary>
        Viewpoint
    }

    /// <summary>コースの名所（トンネル・橋・展望台）がある区間。</summary>
    [Serializable]
    public struct TrackFeature
    {
        public TrackFeatureKind kind;
        [Tooltip("名前（看板などに出す）")] public string name;
        [Tooltip("区間の始まり（曲線の始まりからの距離 [m]）")] public float from;
        [Tooltip("区間の終わり（曲線の始まりからの距離 [m]）")] public float to;
        [Tooltip("道のどちら側にあるか（+1 右、-1 左。展望台用）")] public int side;
    }

    /// <summary>
    /// コース1本の設計図。通る点の並びと、道幅・壁・計測の設定をまとめたもの。
    /// シーン作成メニューがこれをもとに、路面・壁・地形を作る。
    /// </summary>
    [Serializable]
    public class TrackDefinition
    {
        [Tooltip("コースの識別名（セーブデータの記録に使う。変えると記録が引き継がれない）")]
        public string id = "";

        [Tooltip("表示名")]
        public string displayName = "コース";

        public TrackKind kind = TrackKind.Circuit;

        [Tooltip("true なら周回コース（終点が始点につながる）")]
        public bool closed = true;

        [Tooltip("コースが通る点（なめらかな曲線でつながれる）。y は高さ")]
        public List<Vector3> controlPoints = new List<Vector3>();

        [Tooltip("中心線を区切る間隔 [m]")]
        public float sampleSpacing = 2f;

        [Header("道の形")]
        [Tooltip("路面の幅 [m]")]
        public float roadWidth = 10f;

        [Tooltip("路面の外側の、舗装された路肩の幅 [m]")]
        public float shoulderWidth = 0.5f;

        [Tooltip("路肩の外側から壁（ガードレールなど）までの距離 [m]")]
        public float wallOffset = 1f;

        [Tooltip("壁の高さ [m]")]
        public float wallHeight = 0.8f;

        [Tooltip("壁のところまで舗装する（峠: ガードレールの根元まで路肩が続く）。オフなら路肩の外は地面（サーキットのエスケープゾーン）")]
        public bool paveToWall;

        public WallStyle wallStyle = WallStyle.Guardrail;

        [Tooltip("カーブに縁石（赤白の段差）を付ける")]
        public bool curbs;

        [Tooltip("センターライン（中央の白い破線）を引く")]
        public bool centerLine;

        [Tooltip("路面のすぐ外側の地面を、路面より何m下げるか")]
        public float terrainDrop = 0.4f;

        [Header("タイム計測")]
        [Tooltip("スタートライン（曲線の始まりからの距離 [m]）")]
        public float startDistance = 30f;

        [Tooltip("スタート位置は、スタートラインの何m手前か")]
        public float gridBehind = 12f;

        [Tooltip("峠のゴールライン（曲線の始まりからの距離 [m]）。0以下なら終点の80m手前（ゴール後に止まれるように）")]
        public float finishDistance = -1f;

        [Tooltip("セクター（区間タイム）の数")]
        public int sectors = 3;

        [Tooltip("路面の端からこれ以上外へ出たら「コースアウト」として、その周のタイムを無効にする [m]")]
        public float offTrackMargin = 2.5f;

        [Header("雨")]
        public List<PuddleZone> puddleZones = new List<PuddleZone>();

        [Header("名所")]
        [Tooltip("トンネル・橋・展望台の区間")]
        public List<TrackFeature> features = new List<TrackFeature>();

        /// <summary>指定した種類の名所が、このコースにあるか。</summary>
        public bool HasFeature(TrackFeatureKind kind)
        {
            if (features == null) return false;
            foreach (TrackFeature f in features)
                if (f.kind == kind) return true;
            return false;
        }

        /// <summary>その距離が、指定した種類の名所の区間（の前後 margin [m] まで）に入っているか。margin が負なら、区間の端からその分だけ内側。</summary>
        public bool InFeature(TrackFeatureKind kind, float distance, float margin = 0f)
        {
            if (features == null) return false;
            foreach (TrackFeature f in features)
                if (f.kind == kind && distance >= f.from - margin && distance <= f.to + margin) return true;
            return false;
        }

        /// <summary>路面の中心から路面の端まで [m]。</summary>
        public float HalfWidth => roadWidth * 0.5f;

        /// <summary>路面の中心から、舗装（当たり判定のある路面）の端まで [m]。</summary>
        public float PavedEdge => paveToWall ? WallDistance : HalfWidth + shoulderWidth;

        /// <summary>路面の中心から壁まで [m]。</summary>
        public float WallDistance => HalfWidth + shoulderWidth + wallOffset;

        /// <summary>ゴールライン（または周回コースの1周）までの、スタートラインからの距離 [m]。</summary>
        public float RunLength(TrackPath path)
        {
            if (closed) return path.Length;
            float finish = finishDistance > 0f ? finishDistance : path.Length - 80f;
            return finish - startDistance;
        }

        /// <summary>その距離の区間で、水がどれだけたまりやすいか（1=普通）。</summary>
        public float WaterFactorAt(float distance)
        {
            float factor = 1f;
            foreach (PuddleZone zone in puddleZones)
                if (distance >= zone.from && distance <= zone.to) factor = Mathf.Max(factor, zone.waterFactor);
            return factor;
        }
    }
}
