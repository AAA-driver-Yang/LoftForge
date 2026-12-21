using System;
using System.Collections.Generic;
using UnityEngine;

namespace LoftForge
{
    public sealed partial class ModuleLoftForgeFuselage
    {
        // Parameterize only the visible outer triangles. T follows the original
        // normalized station length, U follows correspondence around the ring.
        private sealed class SurfaceGrid
        {
            private readonly int n;
            private readonly float[] points, axis,stations;

            internal SurfaceGrid(IReadOnlyList<LoftStation> rows,LoftStation[] samples,MeshData mesh)
            {
                n=mesh.Sides;
                points=mesh.Points;
                axis=new float[samples.Length];
                float length=StationLoft.Length(samples);
                for(int i=0;i<axis.Length;i++) axis[i]=(samples[i].Y-samples[0].Y)/length;
                stations=new float[rows.Count];
                for(int i=0;i<rows.Count;i++) stations[i]=(rows[i].Y-samples[0].Y)/length;
            }

            internal Vector2 Transfer(Vector2 uv,SurfaceGrid target)
            {
                // A station drag moves the attached skin segment. If stations
                // were added/removed, fall back to normalized axial length.
                if(stations.Length!=target.stations.Length) return uv;
                int r=Array.BinarySearch(stations,uv.y);
                r=Mathf.Clamp(r>=0?r:~r-1,0,stations.Length-2);
                float t=Mathf.InverseLerp(stations[r],stations[r+1],uv.y);
                uv.y=Mathf.Lerp(target.stations[r],target.stations[r+1],t);
                return uv;
            }

            private Vector3 At(int r,int j)
            {
                int p=3*(r*n+(j+n)%n);
                return new Vector3(points[p],points[p+1],points[p+2]);
            }

            // Nearest barycentric coordinates on a triangle, including the
            // edges for an attachment slightly above or below the skin.
            private static Vector2 Nearest(Vector3 p,Vector3 a,Vector3 b,Vector3 c)
            {
                Vector3 ab=b-a,ac=c-a;
                float d1=Vector3.Dot(ab,p-a),d2=Vector3.Dot(ac,p-a);
                if(d1<=0 && d2<=0) return Vector2.zero;
                float d3=Vector3.Dot(ab,p-b),d4=Vector3.Dot(ac,p-b);
                if(d3>=0 && d4<=d3) return Vector2.right;
                float vc=d1*d4-d3*d2;
                if(vc<=0 && d1>=0 && d3<=0 && d1>d3) return new Vector2(d1/(d1-d3),0);
                float d5=Vector3.Dot(ab,p-c),d6=Vector3.Dot(ac,p-c);
                if(d6>=0 && d5<=d6) return Vector2.up;
                float vb=d5*d2-d1*d6;
                if(vb<=0 && d2>=0 && d6<=0 && d2>d6) return new Vector2(0,d2/(d2-d6));
                float va=d3*d6-d5*d4;
                if(va<=0 && d4>=d3 && d5>=d6)
                {
                    float w=(d4-d3)/Math.Max(1e-20f,d4-d3+d5-d6);
                    return new Vector2(1-w,w);
                }
                return new Vector2(vb,vc)/Math.Max(1e-20f,va+vb+vc);
            }

            internal Vector2 Locate(Vector3 p)
            {
                float best=float.PositiveInfinity;
                var uv=Vector2.zero;
                for(int r=0;r<axis.Length-1;r++)
                for(int j=0;j<n;j++)
                {
                    var a=At(r,j); var b=At(r,j+1);
                    var c=At(r+1,j); var d=At(r+1,j+1);
                    Test(a,b,c,false);
                    Test(d,c,b,true);
                    void Test(Vector3 start,Vector3 across,Vector3 along,bool reverse)
                    {
                        Vector2 f=Nearest(p,start,across,along);
                        float dist=(start+(across-start)*f.x+(along-start)*f.y-p).sqrMagnitude;
                        if(dist>=best) return;
                        best=dist;
                        if(reverse) f=Vector2.one-f;
                        uv=new Vector2((j+f.x)/n,Mathf.Lerp(axis[r],axis[r+1],f.y));
                    }
                }
                return uv;
            }

            internal Vector3 Sample(Vector2 uv)
            {
                float u=Mathf.Repeat(uv.x,1)*n;
                int j=(int)u;
                float t=Mathf.Clamp01(uv.y);
                int r=Array.BinarySearch(axis,t);
                r=Mathf.Clamp(r>=0?r:~r-1,0,axis.Length-2);
                float x=u-j,y=Mathf.InverseLerp(axis[r],axis[r+1],t);
                // Match the diagonal used in StationLoft.BuildRings.
                var b=At(r,j+1); var c=At(r+1,j);
                return x+y<=1 ? At(r,j)*(1-x-y)+b*x+c*y :
                    At(r+1,j+1)*(x+y-1)+c*(1-x)+b*(1-y);
            }

            internal Quaternion Orientation(Vector2 uv,Transform model)
            {
                Vector3 along=model.TransformVector(Sample(uv+.001f*Vector2.up)-Sample(uv-.001f*Vector2.up));
                Vector3 across=model.TransformVector(Sample(uv+.01f*Vector2.right)-Sample(uv-.01f*Vector2.right));
                return Vector3.Cross(along,across).sqrMagnitude<1e-16f ? Quaternion.identity :
                    Quaternion.LookRotation(across,along);
            }
        }

        private sealed class Mount
        {
            internal readonly BranchPreview Preview=new BranchPreview();
            internal Vector2 UV;
            internal Vector3 Expected;
        }

        private SurfaceGrid appliedSurface,previewSurface;
        private readonly Dictionary<Part,Mount> mounts=new Dictionary<Part,Mount>();
        private readonly List<Part> removedMounts=new List<Part>();

        private void ClearSurfacePreviews(bool reset)
        {
            foreach(var entry in mounts.Values) entry.Preview.Clear();
            if(reset) mounts.Clear();
        }

        private void FollowSurface(SurfaceGrid next,Camera camera)
        {
            if(appliedSurface==null || next==null) return;
            var model=generated.transform;
            removedMounts.Clear();
            foreach(var pair in mounts)
                if(pair.Key==null || pair.Key.parent!=part || pair.Key.attachMode!=AttachModes.SRF_ATTACH)
                {
                    pair.Value.Preview.Clear();
                    removedMounts.Add(pair.Key);
                }
            foreach(var removed in removedMounts) mounts.Remove(removed);

            foreach(Part child in part.children)
            {
                if(child==null || child.attachMode!=AttachModes.SRF_ATTACH || child.srfAttachNode==null) continue;
                Vector3 contact=child.transform.TransformPoint(child.srfAttachNode.position);
                Vector3 local=model.InverseTransformPoint(contact);
                if(!mounts.TryGetValue(child,out Mount anchor))
                {
                    anchor=new Mount {UV=appliedSurface.Locate(local),Expected=local};
                    mounts.Add(child,anchor);
                }
                // Rebind after a player moves a part with the editor gizmos.
                if((anchor.Expected-local).sqrMagnitude>1e-8f)
                {
                    anchor.Expected=local;
                    anchor.UV=appliedSurface.Locate(local);
                }
                Vector3 from=model.TransformPoint(appliedSurface.Sample(anchor.UV));
                var target=appliedSurface.Transfer(anchor.UV,next);
                Vector3 to=model.TransformPoint(next.Sample(target));
                Quaternion turn=next.Orientation(target,model)*Quaternion.Inverse(appliedSurface.Orientation(anchor.UV,model));
                Matrix4x4 motion=ToPose(from,to,turn);
                if(camera!=null) anchor.Preview.Draw(child,previewMotion*motion,camera);
                else
                {
                    MoveBranch(child,motion);
                    anchor.UV=target;
                    anchor.Expected=model.InverseTransformPoint(child.transform.TransformPoint(child.srfAttachNode.position));
                }
            }
        }
    }
}
