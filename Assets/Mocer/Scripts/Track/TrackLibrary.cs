using System.Collections.Generic;
using UnityEngine;

namespace Mocer.Tracks
{
    /// <summary>
    /// コースの設計図（架空のコース）。シーン作成メニューとテストの両方から使う。
    /// </summary>
    public static class TrackLibrary
    {
        /// <summary>
        /// 峠「霧坂（きりざか）」: 山の斜面を下る約1.8kmの1本道。ヘアピン3つと、S字の連続。
        /// 道幅9m、両側にガードレール。高低差は約120m。
        /// （はじめは道幅7m・ヘアピンの円弧の半径20mだったが、狭くてヘアピンで壁に当たりやすいとの声で、9m・28mに広げた）
        /// </summary>
        public static TrackDefinition CreateTouge()
        {
            // 平面上の通る点 (x, z)。斜面は +x 方向に下っていて、道はその斜面をジグザグに下りる
            Vector2[] plan =
            {
                // 1本目の直線区間（北へ）: ゆるいS字
                new Vector2(0, 0), new Vector2(2, 40), new Vector2(10, 100), new Vector2(-6, 170),
                new Vector2(8, 240), new Vector2(-4, 310), new Vector2(2, 365),
                // ヘアピン1（右）: 半径28mの円弧に沿って点を置く（頂点だけ急にきつくならないように）
                new Vector2(2, 388), new Vector2(10.2f, 407.8f), new Vector2(30, 416), new Vector2(49.8f, 407.8f), new Vector2(58, 388),
                // 2本目（南へ）: 速いS字
                new Vector2(57, 330), new Vector2(67, 260), new Vector2(53, 190), new Vector2(63, 120), new Vector2(59, 72),
                // ヘアピン2（左）
                new Vector2(60, 48), new Vector2(68.2f, 28.2f), new Vector2(88, 20), new Vector2(107.8f, 28.2f), new Vector2(116, 48),
                // 3本目（北へ）
                new Vector2(118, 85), new Vector2(111, 150), new Vector2(125, 220), new Vector2(115, 290), new Vector2(120, 350),
                // ヘアピン3（右）
                new Vector2(120, 372), new Vector2(128.2f, 391.8f), new Vector2(148, 400), new Vector2(167.8f, 391.8f), new Vector2(176, 372),
                // 4本目（南へ）
                new Vector2(177, 330), new Vector2(170, 260), new Vector2(182, 200), new Vector2(174, 148),
                // 麓へ抜ける高速コーナー
                new Vector2(182, 108), new Vector2(206, 78), new Vector2(246, 72), new Vector2(283, 92),
                new Vector2(318, 88), new Vector2(348, 62)
            };

            // 高さ: スタート直後は平ら、そのあとは約7.5%の下り。ヘアピンの前後はゆるくする
            var points = new List<Vector3>();
            float y = 140f, travelled = 0f;
            for (int i = 0; i < plan.Length; i++)
            {
                if (i > 0)
                {
                    float length = Vector2.Distance(plan[i - 1], plan[i]);
                    travelled += length;
                    float grade = travelled < 50f ? 0f : IsSharpTurn(plan, i - 1) || IsSharpTurn(plan, i) ? 0.035f : 0.075f;
                    y -= length * grade;
                }
                points.Add(new Vector3(plan[i].x, y, plan[i].y));
            }

            return new TrackDefinition
            {
                id = "touge_kirizaka",
                displayName = "峠「霧坂」（下り）",
                kind = TrackKind.Touge,
                closed = false,
                controlPoints = points,
                roadWidth = 9f,
                shoulderWidth = 0.6f,
                wallOffset = 0.6f,
                wallHeight = 0.8f,
                wallStyle = WallStyle.Guardrail,
                paveToWall = true,
                curbs = false,
                centerLine = true,
                terrainDrop = 0.4f,
                startDistance = 30f,
                gridBehind = 12f,
                finishDistance = -1f,
                sectors = 3,
                offTrackMargin = 1.5f,
                puddleZones = new List<PuddleZone> { new PuddleZone { from = 700f, to = 800f, waterFactor = 2f } }
            };
        }

        /// <summary>
        /// サーキット「湾岸」: 約2.4kmの周回コース。長いストレート、ヘアピン、シケイン、高速S字。
        /// 道幅12m、カーブには縁石、外側にエスケープゾーン（芝）とタイヤバリア。
        /// </summary>
        public static TrackDefinition CreateCircuit()
        {
            Vector2[] plan =
            {
                // メインストレート（東へ）
                new Vector2(0, 0), new Vector2(150, 0), new Vector2(300, 0), new Vector2(420, 0),
                // 1コーナー（左）
                new Vector2(480, 15), new Vector2(510, 60), new Vector2(510, 110),
                // バックストレート（北へ）→ ヘアピン（左）
                new Vector2(500, 200), new Vector2(480, 250), new Vector2(430, 260), new Vector2(400, 230),
                // シケイン
                new Vector2(370, 190), new Vector2(330, 180), new Vector2(290, 200), new Vector2(250, 190),
                // 高速の左コーナー
                new Vector2(200, 220), new Vector2(150, 280), new Vector2(90, 300),
                // 最終セクション: 左ヘアピン → S字 → 最終コーナー
                new Vector2(30, 290), new Vector2(0, 250), new Vector2(10, 200), new Vector2(40, 150),
                new Vector2(20, 100), new Vector2(-30, 70), new Vector2(-40, 30), new Vector2(-20, 5)
            };

            const float scale = 1.4f;
            var points = new List<Vector3>();
            foreach (Vector2 p in plan) points.Add(new Vector3(p.x * scale, 0f, p.y * scale));

            return new TrackDefinition
            {
                id = "circuit_wangan",
                displayName = "サーキット「湾岸」",
                kind = TrackKind.Circuit,
                closed = true,
                controlPoints = points,
                roadWidth = 12f,
                shoulderWidth = 0f,
                wallOffset = 14f,
                wallHeight = 1.0f,
                wallStyle = WallStyle.TireBarrier,
                curbs = true,
                centerLine = false,
                terrainDrop = 0.05f,
                startDistance = 150f,
                gridBehind = 12f,
                sectors = 3,
                offTrackMargin = 2.5f,
                puddleZones = new List<PuddleZone> { new PuddleZone { from = 480f, to = 600f, waterFactor = 2f } }
            };
        }

        /// <summary>i番目の点で、向きが大きく変わるか（ヘアピンの一部か）。</summary>
        static bool IsSharpTurn(Vector2[] plan, int i)
        {
            if (i <= 0 || i >= plan.Length - 1) return false;
            Vector2 a = plan[i] - plan[i - 1], b = plan[i + 1] - plan[i];
            return Vector2.Angle(a, b) > 35f;
        }
    }
}
