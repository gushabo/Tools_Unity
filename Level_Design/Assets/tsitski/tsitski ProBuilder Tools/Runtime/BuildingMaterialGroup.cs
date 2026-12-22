using UnityEngine;
using Tsitski.Core;

namespace Tsitski.ProBuilderTools {
    [CreateAssetMenu(menuName = "tsitski ProBuilder Tools/Building Material Group", fileName = "Building Material Group")]
    public class BuildingMaterialGroup : ScriptableObject {
        [Tooltip(Tooltips.MaterialSetupType)] public BuildingSetupType setupType;
        [Tooltip(Tooltips.SimpleMaterial)] public Material material;
        [Tooltip(Tooltips.InsideWall)] public Material insideWall;
        [Tooltip(Tooltips.OutsideWall)] public Material outsideWall;
        [Tooltip(Tooltips.InsideFloor)] public Material insideFloor;
        [Tooltip(Tooltips.OutsideFloor)] public Material outsideFloor;
        [Tooltip(Tooltips.InsideRoof)] public Material insideRoof;
        [Tooltip(Tooltips.OutsideRoof)] public Material outsideRoof;
        [Tooltip(Tooltips.InsideTrim)] public Material insideTrim;
        [Tooltip(Tooltips.OutsideTrim)] public Material outsideTrim;
        [Tooltip(Tooltips.InsideDistance)] [Min(0.1f)] public float insideDistance = 30f;
        [Tooltip(Tooltips.SortIgnorePrefabs)] public bool ignorePrefabs = true;
    }
}
