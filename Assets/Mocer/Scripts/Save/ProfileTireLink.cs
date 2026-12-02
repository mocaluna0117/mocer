using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.Save
{
    /// <summary>
    /// プレイヤーの車に付けて、タイヤの摩耗をセーブデータと結びつける。
    ///  ・始まったとき、セーブされているタイヤの摩耗を車に戻す（温度は冷えた状態から）
    ///  ・ときどき（10秒ごと）と、シーンを抜けるときに、いまの摩耗を保存する
    /// これで、走って減ったタイヤは次に遊ぶときも減ったまま（新品にするにはお金がかかる）。
    /// </summary>
    [DefaultExecutionOrder(-30)]
    [RequireComponent(typeof(VehicleController))]
    public class ProfileTireLink : MonoBehaviour
    {
        [Tooltip("何秒ごとに保存するか")]
        public float saveInterval = 10f;

        VehicleController car;
        float timer;

        void Start()
        {
            car = GetComponent<VehicleController>();
            Restore(car, GameProfile.Current);
        }

        void Update()
        {
            timer += Time.unscaledDeltaTime;
            if (timer < saveInterval) return;
            timer = 0f;
            SaveNow();
        }

        void OnDisable()
        {
            SaveNow();
        }

        void OnApplicationQuit()
        {
            SaveNow();
        }

        void SaveNow()
        {
            if (car == null || !car.IsReady) return;
            Store(car, GameProfile.Current);
            GameProfile.Save();
        }

        /// <summary>車のタイヤの状態をセーブデータに書く（保存はしない）。</summary>
        public static void Store(VehicleController car, PlayerProfile profile)
        {
            profile.tires.Clear();
            foreach (TireState t in car.tires) profile.tires.Add(t);
        }

        /// <summary>セーブデータのタイヤの摩耗を車に戻す。記録が無ければ何もしない。</summary>
        public static void Restore(VehicleController car, PlayerProfile profile)
        {
            if (profile.tires == null || profile.tires.Count != 4) return;
            for (int i = 0; i < 4; i++)
                car.tires[i] = new TireState { wear = Mathf.Clamp01(profile.tires[i].wear), temperature = car.startTireTemperature };
        }
    }
}
