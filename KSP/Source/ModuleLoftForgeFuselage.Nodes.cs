using UnityEngine;
using System.Collections.Generic;

namespace LoftForge
{
    public sealed partial class ModuleLoftForgeFuselage
    {
        // Preview attached rigid meshes without moving Transforms, colliders,
        // or FAR mesh sources. Do not take ownership of already hidden renderers.
        private sealed class BranchPreview
        {
            private struct Entry
            {
                public MeshRenderer Renderer;
                public MeshFilter Filter;
                public Material[] Materials;
            }
            private readonly List<Entry> entries=new List<Entry>();
            private Part root;

            internal void Clear()
            {
                foreach(var item in entries)
                    if(item.Renderer!=null) item.Renderer.forceRenderingOff=false;
                entries.Clear();
                root=null;
            }

            internal void Draw(Part child,Matrix4x4 motion,Camera camera)
            {
                if(child==null || motion==Matrix4x4.identity) { Clear(); return; }
                if(child!=root)
                {
                    Clear();
                    root=child;
                    foreach(var renderer in child.GetComponentsInChildren<MeshRenderer>())
                    {
                        var filter=renderer.GetComponent<MeshFilter>();
                        if(!renderer.enabled || renderer.forceRenderingOff || filter==null || filter.sharedMesh==null) continue;
                        Material[] materials=renderer.sharedMaterials;
                        if(materials.Length==0) continue;
                        entries.Add(new Entry {Renderer=renderer,Filter=filter,Materials=materials});
                        renderer.forceRenderingOff=true;
                    }
                }
                foreach(var item in entries)
                {
                    var renderer=item.Renderer;
                    if(renderer==null || !renderer.enabled || !renderer.gameObject.activeInHierarchy || item.Filter==null) continue;
                    var source=item.Filter.sharedMesh;
                    if(source==null) continue;
                    Matrix4x4 matrix=motion*renderer.transform.localToWorldMatrix;
                    for(int i=0;i<source.subMeshCount;i++)
                    {
                        Material material=item.Materials[Mathf.Min(i,item.Materials.Length-1)];
                        if(material!=null) Graphics.DrawMesh(source,matrix,material,renderer.gameObject.layer,camera,i);
                    }
                }
            }
        }

        private BranchPreview topPreview,bottomPreview;
        private LoftStation[] appliedRows;
        private Matrix4x4 previewMotion=Matrix4x4.identity;

        private static Quaternion Frame(LoftStation s) =>
            Quaternion.AngleAxis(s.TiltZ,Vector3.forward)*Quaternion.AngleAxis(s.TiltX,Vector3.right)*
            Quaternion.AngleAxis(s.Roll,Vector3.up);

        private Vector3 NodeCenter(LoftStation s) =>
            DesignVector(new Vector3(s.X,s.Y,s.Z));

        private static Matrix4x4 ToPose(Vector3 oldPoint,Vector3 newPoint,Quaternion rotation) =>
            Matrix4x4.TRS(newPoint-rotation*oldPoint,rotation,Vector3.one);

        private Matrix4x4 EndMotion(AttachNode node,IReadOnlyList<LoftStation> rows)
        {
            if(appliedRows==null || node==null) return Matrix4x4.identity;
            bool top=node.id=="top";
            var old=appliedRows[top?appliedRows.Length-1:0];
            var next=rows[top?rows.Count-1:0];
            var tr=part.transform;
            var q=tr.rotation*NodeFrame(next)*Quaternion.Inverse(NodeFrame(old))*Quaternion.Inverse(tr.rotation);
            return ToPose(tr.TransformPoint(node.position),tr.TransformPoint(NodeCenter(next)),q);
        }

        private Matrix4x4 ParentMotion(IReadOnlyList<LoftStation> rows)
        {
            if(part.parent==null) return Matrix4x4.identity;
            var node=part.FindAttachNodeByPart(part.parent);
            return node!=null && (node.id=="top" || node.id=="bottom") ?
                EndMotion(node,rows).inverse : Matrix4x4.identity;
        }

        private void DrawBranch(BranchPreview branch,string id,IReadOnlyList<LoftStation> rows,Camera camera)
        {
            var node=part.FindAttachNode(id);
            if(node==null || node.attachedPart==null || node.attachedPart.parent!=part)
            {
                branch.Clear();
                return;
            }
            branch.Draw(node.attachedPart,previewMotion*EndMotion(node,rows),camera);
        }

        // Transform the whole hierarchy once. Preserve editor offset and
        // rotation gizmo deltas relative to the new attachment frame.
        private static void MoveBranch(Part branch,Matrix4x4 motion)
        {
            var tr=branch.transform;
            Vector3 old=tr.position, next=motion.MultiplyPoint3x4(old);
            Quaternion delta=motion.rotation;
            if((next-old).sqrMagnitude<1e-12f && delta==Quaternion.identity) return;
            tr.SetPositionAndRotation(next,delta*tr.rotation);
            if(branch.parent!=null) branch.attPos0+=branch.parent.transform.InverseTransformVector(next-old);
            if(delta!=Quaternion.identity) RotateRest(branch,delta);
        }

        private static void RotateRest(Part root,Quaternion rotation)
        {
            root.attRotation0=rotation*root.attRotation0;
            foreach(var child in root.children) RotateRest(child,rotation);
        }

        private void UpdateNodes(LoftStation[] stations,SurfaceGrid surface,bool moveAttached)
        {
            if(moveAttached)
            {
                MoveBranch(part,ParentMotion(stations));
                FollowSurface(surface,null);
            }
            foreach(AttachNode node in part.attachNodes)
            {
                if(node.id!="top" && node.id!="bottom") continue;
                bool top=node.id=="top";
                var end=stations[top ? stations.Length-1 : 0];
                if(moveAttached && node.attachedPart!=null && node.attachedPart.parent==part)
                    MoveBranch(node.attachedPart,EndMotion(node,stations));

                var basis=Frame(end);
                node.position=NodeCenter(end);
                node.orientation=DesignVector(basis*(top ? Vector3.up : Vector3.down));
                node.secondaryAxis=DesignVector(basis*Vector3.right);
                // KSP SetMirror derives live vectors from the unscaled originals.
                node.originalPosition=Vector3.Scale(node.position,part.mirrorVector);
                node.originalOrientation=Vector3.Scale(node.orientation,part.mirrorVector);
                node.originalSecondaryAxis=Vector3.Scale(node.secondaryAxis,part.mirrorVector);
                Vector3 point=part.transform.TransformPoint(node.position);
                if(node.nodeTransform!=null && node.nodeTransform!=part.transform)
                {
                    node.nodeTransform.position=point;
                    node.nodeTransform.forward=part.transform.TransformDirection(node.orientation);
                }
                if(node.icon!=null) node.icon.transform.position=point;
            }
            appliedRows=stations;
            appliedSurface=surface;
            if(!moveAttached) ClearSurfacePreviews(true);
        }
    }
}
