using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.Cameras
{
    /// <summary>
    /// 車を後ろから追いかけるカメラ。
    ///
    /// 車の「向き」だけを追うと、ドリフト中に画面が横を向いて進行方向が見えなくなる。
    /// そこで「車の向き」と「実際に進んでいる方向」を混ぜた方向の後ろにカメラを置く。
    /// </summary>
    public class ChaseCamera : MonoBehaviour
    {
        public VehicleController target;

        [Header("位置")]
        [Tooltip("車からの距離 [m]")]
        public float distance = 6.2f;
        [Tooltip("カメラの高さ [m]")]
        public float height = 2.1f;
        [Tooltip("注視点の高さ [m]")]
        public float lookHeight = 1.0f;

        [Header("動き")]
        [Tooltip("進行方向をどれだけ重視するか。0=車の向きだけ, 1=進行方向だけ")]
        [Range(0f, 1f)] public float velocityWeight = 0.55f;
        [Tooltip("向きの追従の速さ。大きいほどキビキビ追う")]
        public float rotationSharpness = 5f;

        [Header("視野角（スピード感）")]
        public float baseFov = 60f;
        [Tooltip("この速度 [km/h] で視野角が最大まで広がる")]
        public float fovSpeedKmh = 180f;
        public float maxFovBoost = 14f;

        Camera cam;
        Vector3 smoothedDirection = Vector3.forward;

        void Awake()
        {
            cam = GetComponent<Camera>();
        }

        void Start()
        {
            if (target != null)
            {
                smoothedDirection = Flatten(target.transform.forward);
                SnapToTarget();
            }
        }

        // 車が動いた後にカメラを動かしたいので LateUpdate を使う
        void LateUpdate()
        {
            if (target == null || target.Body == null) return;

            Transform car = target.transform;
            Vector3 carForward = Flatten(car.forward);
            Vector3 velocity = target.Body.linearVelocity;
            velocity.y = 0f;
            float speed = velocity.magnitude;

            // 低速やバック中は進行方向が当てにならないので、車の向きを使う
            float weight = velocityWeight * Mathf.InverseLerp(3f, 12f, speed);
            if (Vector3.Dot(velocity, carForward) < 0f) weight = 0f;
            Vector3 desired = Vector3.Slerp(carForward, speed > 0.1f ? velocity / speed : carForward, weight);

            // なめらかに追従（フレームレートが変わっても同じ速さになる書き方）
            float blend = 1f - Mathf.Exp(-rotationSharpness * Time.deltaTime);
            smoothedDirection = Vector3.Slerp(smoothedDirection, desired, blend).normalized;

            SnapToTarget();

            if (cam != null)
            {
                float boost = maxFovBoost * Mathf.Clamp01(target.SpeedKmh / fovSpeedKmh);
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, baseFov + boost, blend);
            }
        }

        void SnapToTarget()
        {
            Vector3 carPosition = target.transform.position;
            transform.position = carPosition - smoothedDirection * distance + Vector3.up * height;
            transform.rotation = Quaternion.LookRotation(carPosition + Vector3.up * lookHeight - transform.position, Vector3.up);
        }

        static Vector3 Flatten(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
        }
    }
}
