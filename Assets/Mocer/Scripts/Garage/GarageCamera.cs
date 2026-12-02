using UnityEngine;

namespace Mocer.Garage
{
    /// <summary>
    /// ガレージのカメラ。画面の左側はメニューで隠れるので、車が右側の空いている所の真ん中に収まるよう、
    /// 画面の縦横比に合わせてカメラの距離と向きを毎フレーム調整する（横長でも縦長に近い画面でも車が隠れない）。
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class GarageCamera : MonoBehaviour
    {
        [Tooltip("映す車（回転台）")]
        public Transform target;

        [Tooltip("車の中心の高さ [m]")]
        public float targetHeight = 0.55f;

        [Tooltip("車がすっぽり入る球の半径 [m]。車の長さの半分より少し大きめ")]
        public float radius = 2.9f;

        Camera cam;
        Vector3 viewDirection; // シーンに置いた向き（車をどの角度から見るか）
        float baseDistance;

        Vector3 TargetPoint => (target != null ? target.position : Vector3.zero) + Vector3.up * targetHeight;

        void Awake()
        {
            cam = GetComponent<Camera>();
            Vector3 toTarget = TargetPoint - transform.position;
            baseDistance = toTarget.magnitude;
            viewDirection = toTarget / Mathf.Max(baseDistance, 0.01f);
        }

        void LateUpdate() { Frame(cam.pixelWidth, cam.pixelHeight); }

        /// <summary>画面の大きさ（ピクセル）に合わせて、車が右側の空いている所に収まるよう置き直す。</summary>
        public void Frame(float width, float height)
        {
            if (cam == null || width <= 0f || height <= 0f) return;
            float scale = GarageUI.CanvasScale(width, height);
            float left = (GarageUI.ContentRight + 12f) * scale;     // メニューの右端
            float freeWidth = Mathf.Max(width - left, width * 0.3f);
            float centerX = left + freeWidth * 0.5f;
            float centerY = height * 0.5f + 30f * scale;              // 右下の性能表示を避けて少し上

            // 車（半径 radius の球）が、空いている幅の9割・高さの7割に収まる距離まで下がる
            float tanHalfV = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float byWidth = radius * height / (tanHalfV * 0.9f * freeWidth);
            float byHeight = radius / (tanHalfV * 0.7f);
            float distance = Mathf.Max(baseDistance, byWidth, byHeight);
            transform.position = TargetPoint - viewDirection * distance;

            // 車が画面の (centerX, centerY) に映るよう、そのぶんだけカメラを車から外した向きにする
            float tanHalfH = tanHalfV * width / height;
            float ndcX = centerX / width * 2f - 1f;
            float ndcY = centerY / height * 2f - 1f;
            float yaw = Mathf.Atan(ndcX * tanHalfH) * Mathf.Rad2Deg;
            float pitch = Mathf.Atan(ndcY * tanHalfV) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.LookRotation(viewDirection) * Quaternion.Euler(pitch, -yaw, 0f);
        }
    }
}
