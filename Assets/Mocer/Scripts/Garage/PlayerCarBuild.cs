using Mocer.Save;
using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.Garage
{
    /// <summary>
    /// プレイヤーの車に、ガレージで選んだ車種・パーツ・タイヤ・セッティング・色を反映する。
    /// シーンが始まったとき（車が走り出す前）に、性能データと見た目を作り直す。
    /// 最初の車（Kaze 200T）は、シーンに置いてある性能データ（インスペクターで調整できる）を元にする。
    /// </summary>
    [DefaultExecutionOrder(-40)]
    [RequireComponent(typeof(VehicleController))]
    public class PlayerCarBuild : MonoBehaviour
    {
        /// <summary>パーツを付ける前の、素の性能データ。</summary>
        public CarSpec BaseSpec { get; private set; }

        VehicleController car;

        void Start()
        {
            car = GetComponent<VehicleController>();
            string id = GameProfile.Current.currentCar;
            BaseSpec = string.IsNullOrEmpty(id) || id == CarCatalog.StarterId ? car.spec : CarCatalog.Create(id);
            Apply();
        }

        /// <summary>いまのセーブデータの内容で、性能を作り直す（ガレージで変えたあとに呼ぶ）。</summary>
        public void Apply()
        {
            if (car == null) car = GetComponent<VehicleController>();
            if (BaseSpec == null) BaseSpec = car.spec;
            car.spec = GarageLogic.BuildSpec(BaseSpec, GameProfile.Current);
            car.Setup();
            // 見た目（車種の形・色・ウイング）も合わせる（見た目の無いテスト用の車はそのまま）
            if (CarFactory.HasVisuals(car)) CarFactory.RebuildBody(car, GarageLogic.Look(GameProfile.Current));
        }
    }
}
