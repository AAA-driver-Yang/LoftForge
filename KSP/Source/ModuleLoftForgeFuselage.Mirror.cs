using UnityEngine;

namespace LoftForge
{
    public sealed partial class ModuleLoftForgeFuselage
    {
        // Canonical station coordinates -> this part's local coordinates.
        // Both sides keep the same profile, including asymmetric polygons.
        private Matrix4x4 design=Matrix4x4.identity;
        private Part lastMate;
        private Vector3 lastMirror,lastMateMirror,hostScale;
        private int checkFlightFrame;

        private Part MirrorMate()
        {
            var peers=part.symmetryCounterparts;
            if(part.symMethod!=SymmetryMethod.Mirror || peers==null || peers.Count!=1) return null;
            Part other=peers[0];
            return other!=null && other!=part && other.partInfo==part.partInfo ? other : null;
        }

        private static bool Negative(Vector3 scale) => scale.x*scale.y*scale.z<0;

        private void AlignHull(bool force)
        {
            var visual=generated.transform;
            Transform host=visual.parent, own=part.transform;
            var mate=MirrorMate();
            Vector3 m=part.mirrorVector, n=mate==null ? Vector3.one : mate.mirrorVector;
            bool same=!force && mate==lastMate && lastMirror==m && lastMateMirror==n && hostScale==host.localScale;
            // While placing a stack, KSP can create the pair at coincident
            // positions before moving it onto the two nodes. Re-check the
            // relative basis even if the counterpart and mirror flags match.
            if(same && (mate==null || !HighLogic.LoadedSceneIsEditor)) return;
            lastMate=mate;
            lastMirror=m;
            lastMateMirror=n;
            hostScale=host.localScale;

            // Mirrored stack pairs often have mir=1,1,1 on BOTH sides.
            // Use the pair's plane, not the side from which editing started.
            var next=Matrix4x4.Scale(m);
            if(mate!=null)
            {
                var other=mate.transform;
                var delta=own.position-other.position;
                var root=part.localRoot!=null ? part.localRoot.transform : own.root;
                float side=Vector3.Dot(delta,root.right);
                bool reflected=Negative(m)!=Negative(n) ? Negative(m) :
                    Mathf.Abs(side)>.0001f ? side<0 : part.persistentId>mate.persistentId;
                if(delta.sqrMagnitude>1e-8f)
                {
                    next=Matrix4x4.identity;
                    if(reflected)
                    {
                        Vector3 normal=delta.normalized;
                        Vector3 Axis(Vector3 axis) => own.InverseTransformDirection(
                            Vector3.Reflect(other.TransformDirection(axis),normal));
                        next.SetColumn(0,Axis(Vector3.right));
                        next.SetColumn(1,Axis(Vector3.up));
                        next.SetColumn(2,Axis(Vector3.forward));
                    }
                }
            }

            if(same && (next.GetColumn(0)-design.GetColumn(0)).sqrMagnitude<1e-9f &&
                (next.GetColumn(1)-design.GetColumn(1)).sqrMagnitude<1e-9f &&
                (next.GetColumn(2)-design.GetColumn(2)).sqrMagnitude<1e-9f) return;
            // Account for a negative scale KSP has already applied to model.
            // Applying the reflection twice would reproduce the original bug.
            Vector3 InHost(Vector3 axis) => host.InverseTransformVector(own.TransformVector(next.MultiplyVector(axis)));
            Vector3 x=InHost(Vector3.right),y=InHost(Vector3.up),z=InHost(Vector3.forward);
            if(x.sqrMagnitude<1e-10f || y.sqrMagnitude<1e-10f || z.sqrMagnitude<1e-10f) return;
            design=next;
            visual.localPosition=host.InverseTransformPoint(own.position);
            visual.localRotation=Quaternion.LookRotation(z,y);
            visual.localScale=new Vector3(Vector3.Dot(x,Vector3.Cross(y,z))<0?-x.magnitude:x.magnitude,y.magnitude,z.magnitude);
            if(appliedRows==null) return;
            UpdateNodes(appliedRows,appliedSurface,false);
            if(!refreshPending) StartCoroutine(RefreshAfterGeometry());
        }

        private Vector3 DesignVector(Vector3 v) => design.MultiplyVector(v);

        private Quaternion NodeFrame(LoftStation s)
        {
            var q=Frame(s);
            var inverse=design.transpose;
            Vector3 Axis(Vector3 v)=>DesignVector(q*inverse.MultiplyVector(v));
            return Quaternion.LookRotation(Axis(Vector3.forward),Axis(Vector3.up));
        }
    }
}
