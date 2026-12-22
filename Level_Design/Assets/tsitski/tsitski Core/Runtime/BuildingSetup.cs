using UnityEngine;

namespace Tsitski.Core {
    public enum BuildingSetupType {
        Simple,
        Complex
    }

    public enum BuildingSlot {
        InsideWall,
        OutsideWall,
        InsideFloor,
        OutsideFloor,
        InsideRoof,
        OutsideRoof,
        InsideTrim,
        OutsideTrim
    }

    public interface IBuildingPart {
        bool buildingRoof { get; }
        bool buildingWallDetail { get; }
        bool? generatedInterior { get; }
    }

    public interface ICutSource {
        Collider uncutCollider { get; }
        Collider cutCollider { get; }
    }

    public interface IBuildingFaceSlots {
        BuildingSlot? FaceSlot(int face, int faceCount, Vector3 normal);
    }
}
