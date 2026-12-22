using System;

namespace Tsitski.Core {
    [AttributeUsage(AttributeTargets.Field)]
    public class OrientedBoundsGizmoAttribute : Attribute {
        public readonly bool local;
        // Draw only while selected, even when Gizmos Only On Selected is off
        public bool selectedOnly;

        public OrientedBoundsGizmoAttribute(bool local = false) {
            this.local = local;
        }
    }
}
