using System;
using System.Collections.Generic;
using UnityEngine;

namespace LoftForge
{
    public sealed partial class ModuleLoftForgeFuselage
    {
        private Mesh preview;
        private readonly List<ModuleLoftForgeFuselage> previewPeers=
            new List<ModuleLoftForgeFuselage>();
        private MeshRenderer committed;
        private bool previewDirty;
        private float nextPreview;
        private int sceneControl, sceneKind;
        private Snapshot sceneBefore;
        private Vector2 press;
        private Vector3 localAxis;
        private Plane dragPlane;
        private Vector3 initialPoint;
        private Matrix4x4 worldToPart;
        private float[] previewPoints;
        private readonly int[] ringOffsets=new int[StationLoft.MaxStations];
        private Vector2[] ringPixels=new Vector2[StationLoft.RenderSides];
        private static readonly Color Gold=new Color(1,.72f,.19f);
        private static readonly Color Cyan=new Color(.25f,1,.86f);
        private static readonly Color Blue=new Color(.34f,.73f,1);

        // A transient draw call has no MeshFilter for FAR to discover. The
        // original renderer stays enabled and owns the committed mesh.
        public void LateUpdate()
        {
            if(!started || part==null || generated==null) return;
            // Symmetry links can be installed after OnStart when copying a branch.
            if(HighLogic.LoadedSceneIsEditor) AlignHull(false);
            else if(checkFlightFrame<8) { checkFlightFrame++; AlignHull(false); }
            if(windowOwner!=this || !HighLogic.LoadedSceneIsEditor) return;
            Camera cam=EditorLogic.fetch?.editorCamera;
            if(committed==null) committed=generated.GetComponent<MeshRenderer>();
            if(cam==null || committed==null)
            {
                RestoreRenderer();
                foreach(var peer in previewPeers) if(peer!=null) peer.RestoreRenderer();
                return;
            }
            if(previewDirty && Time.unscaledTime>=nextPreview)
            {
                if(preview==null) preview=new Mesh {name="LoftForge draft"};
                var samples=LoftCurve.Sample(draft);
                var data=BodyGeometry.Build(samples,Kind,ClampWall(draft,draftWall));
                previewSurface=new SurfaceGrid(draft,samples,data);
                previewVolume=BodyGeometry.Volume(data);
                previewPoints=data.Points;
                if(ringPixels.Length!=data.Sides) ringPixels=new Vector2[data.Sides];
                for(int i=1;i<draft.Count;i++)
                    ringOffsets[i]=ringOffsets[i-1]+LoftCurve.Divisions(draft[i-1],draft[i]);
                FillMesh(preview,data,true);
                nextPreview=Time.unscaledTime+1f/30;
                previewDirty=false;
            }
            if(preview==null) return;
            var material=Paint(ref draftMaterial,draftPaint,committed.sharedMaterial);
            CollectGroup();
            for(int i=previewPeers.Count-1;i>=0;i--)
                if(previewPeers[i]==null || !group.Contains(previewPeers[i]))
                {
                    if(previewPeers[i]!=null) previewPeers[i].RestoreRenderer();
                    previewPeers.RemoveAt(i);
                }
            foreach(var peer in group)
            {
                if(peer.generated==null) continue;
                if(peer!=this && !previewPeers.Contains(peer)) previewPeers.Add(peer);
                peer.DrawDraft(preview,draft,cam,material,previewSurface,sceneControl!=0);
            }
        }

        private void DrawDraft(Mesh shape,IReadOnlyList<LoftStation> rows,Camera cam,Material material,SurfaceGrid surface,bool dragging)
        {
            if(committed==null) committed=generated.GetComponent<MeshRenderer>();
            // Keep the handle under the cursor during a 3D drag of the
            // parent-side end. Freeze the whole symmetry group together,
            // then re-seat both ends against their parents on release.
            if(!dragging) previewMotion=ParentMotion(rows);
            if(topPreview==null) { topPreview=new BranchPreview(); bottomPreview=new BranchPreview(); }
            DrawBranch(topPreview,"top",rows,cam);
            DrawBranch(bottomPreview,"bottom",rows,cam);
            FollowSurface(surface,cam);
            Graphics.DrawMesh(shape,previewMotion*generated.transform.localToWorldMatrix,material,generated.layer,cam);
            committed.forceRenderingOff=true;
        }

        private void RestoreRenderer()
        {
            if(committed!=null) committed.forceRenderingOff=false;
            topPreview?.Clear();
            bottomPreview?.Clear();
            ClearSurfacePreviews(false);
            previewMotion=Matrix4x4.identity;
        }

        private void ReleasePreview()
        {
            RestoreRenderer();
            foreach(var peer in previewPeers) if(peer!=null) peer.RestoreRenderer();
            previewPeers.Clear();
            if(preview!=null) Destroy(preview);
            preview=null;
            if(draftMaterial!=null) Destroy(draftMaterial);
            draftMaterial=null;
            previewSurface=null;
            previewPoints=null;
            nextPreview=0;
            if(sceneControl!=0 && Event.current!=null && GUIUtility.hotControl==sceneControl) GUIUtility.hotControl=0;
            sceneControl=0;
            sceneBefore=null;
        }

        private bool Project(Camera camera,Transform model,Vector3 local,out Vector2 gui)
        {
            Vector3 pixel=camera.WorldToScreenPoint(previewMotion.MultiplyPoint3x4(model.TransformPoint(local)));
            gui=GUIUtility.ScreenToGUIPoint(new Vector2(pixel.x,Screen.height-pixel.y));
            return pixel.z>camera.nearClipPlane;
        }

        private static Ray CursorRay(Camera camera,Vector2 gui)
        {
            Vector2 screen=GUIUtility.GUIToScreenPoint(gui);
            return camera.ScreenPointToRay(new Vector3(screen.x,Screen.height-screen.y,0));
        }

        private Vector3 RingPoint(LoftStation s,int index)
        {
            s.Position(index,ringPixels.Length,out float x,out float y,out float z);
            return new Vector3(x,y,z);
        }

        private bool DrawHangar()
        {
            int id=GUIUtility.GetControlID(0x4C4648,FocusType.Passive);
            var e=Event.current;
            Camera cam=EditorLogic.fetch?.editorCamera;
            if(sceneControl!=0)
            {
                bool cancel=cam==null || !Application.isFocused ||
                    (e.type==EventType.KeyDown && e.keyCode==KeyCode.Escape);
                if(cancel || e.rawType==EventType.MouseUp && e.button==0 ||
                    e.type==EventType.Repaint && !Input.GetMouseButton(0))
                {
                    if(cancel) Restore(sceneBefore);
                    else
                    {
                        if(e.rawType==EventType.MouseUp && e.button==0) MoveHandle(cam,e.mousePosition);
                        if(!Same(draft[selected],sceneBefore.Rows[selected])) Remember(sceneBefore);
                    }
                    if(GUIUtility.hotControl==sceneControl) GUIUtility.hotControl=0;
                    if(editMessage=="EdgeOn") editMessage="";
                    sceneControl=0;
                    sceneBefore=null;
                    if(e.type==EventType.MouseUp || e.type==EventType.KeyDown) e.Use();
                }
                else if(e.rawType==EventType.MouseDrag && e.button==0)
                {
                    MoveHandle(cam,e.mousePosition);
                    if(e.type!=EventType.Used) e.Use();
                }
            }
            if(painting || !showHandles || cam==null || generated==null || dragControl!=0) return false;
            bool paint=e.type==EventType.Repaint;
            bool pick=e.type==EventType.MouseDown && e.button==0 && GUIUtility.hotControl==0;
            if(!paint && !pick && e.type!=EventType.MouseMove) return sceneControl!=0 || editorLock;
            bool blocked=panel.Contains(e.mousePosition);
            Transform model=generated.transform;
            int hit=-1,kind=StationPlot.RingOnly;
            float nearest=64;
            Vector3 anchor=Vector3.zero,axis=Vector3.zero;
            for(int i=0;i<draft.Count;i++)
            {
                bool cached=!previewDirty && previewPoints!=null;
                bool visible=true;
                for(int j=0;j<ringPixels.Length;j++)
                {
                    int offset=3*(ringOffsets[i]*ringPixels.Length+j);
                    Vector3 point=cached ? new Vector3(previewPoints[offset],previewPoints[offset+1],previewPoints[offset+2])
                                         : RingPoint(draft[i],j);
                    visible &= Project(cam,model,point,out ringPixels[j]);
                }
                if(!visible) continue;
                for(int j=0;j<ringPixels.Length;j++)
                {
                    Vector2 a=ringPixels[j],b=ringPixels[(j+1)%ringPixels.Length];
                    if(paint) Line(a,b,i==selected?2.5f:1.2f,i==selected?Gold:new Color(.55f,.92f,1,.58f));
                    Vector2 d=b-a;
                    float t=Mathf.Clamp01(Vector2.Dot(e.mousePosition-a,d)/Mathf.Max(.001f,d.sqrMagnitude));
                    float dist=(a+d*t-e.mousePosition).sqrMagnitude;
                    if(dist<nearest) { hit=i; nearest=dist; }
                }
            }

            nearest=121;
            LoftStation row=draft[selected];
            Vector3 center=new Vector3(row.X,row.Y,row.Z);
            if(hangarMode==HangarMode.Position && Project(cam,model,center,out Vector2 cp))
            {
                Handle(center,StationPlot.Centre,Vector3.zero,Gold);
                // An axial lever stays a useful length under camera zoom.
                if(Project(cam,model,center+Vector3.up*.1f,out Vector2 tip) && (tip-cp).magnitude>1)
                {
                    Vector3 end=center+Vector3.up*((selected==0 ? -6f : 6f)/(tip-cp).magnitude);
                    if(Project(cam,model,end,out Vector2 arrow))
                    {
                        if(paint) Line(cp,arrow,2,Gold);
                        Handle(end,StationPlot.Axial,Vector3.up,Gold);
                    }
                }
            }
            else if(hangarMode==HangarMode.Scale)
            {
                for(int j=0;j<4;j++)
                {
                    int sign=j<2?1:-1;
                    bool width=j%2==0;
                    Handle(RingPoint(row,j*ringPixels.Length/4),sign*(width?StationPlot.Right:StationPlot.Bottom),
                           Frame(row)*(width?Vector3.right:Vector3.forward),width?Cyan:Blue);
                }
            }
            else if(hangarMode==HangarMode.Section && row.Outline!=null)
            {
                var poly=row.Outline;
                for(int j=0;j<poly.Size;j++)
                    if(!poly.IsAnchor(j))
                    {
                        int slot=poly.Slot(j)*ringPixels.Length/(poly.Detailed?SectionOutline.Detail:StationLoft.RenderSides);
                        Handle(RingPoint(row,slot),StationPlot.Vertex+j,Vector3.zero,j==selectedEdge?Gold:Color.green);
                    }
                if(selectedEdge<poly.Size && poly.Mode(selectedEdge)!=EdgeMode.Straight)
                for(int e1=0;e1<2;e1++)
                {
                    poly.Handle(selectedEdge,e1,out float x,out float z);
                    var grip=center+Frame(row)*new Vector3(x*row.Width*.5f,0,z*row.Height*.5f);
                    int slot=poly.Slot((selectedEdge+e1)%poly.Size)*ringPixels.Length/(poly.Detailed?SectionOutline.Detail:StationLoft.RenderSides);
                    Color tint=e1==0?Coral:Violet;
                    if(paint && Project(cam,model,grip,out var u) && Project(cam,model,RingPoint(row,slot),out var v))
                        Line(u,v,1.5f,tint);
                    Handle(grip,StationPlot.Handle+2*selectedEdge+e1,Vector3.zero,tint);
                }
            }
            else if(hangarMode==HangarMode.Tilt || hangarMode==HangarMode.Rotation)
            {
                nearest=64;
                if(hangarMode==HangarMode.Rotation) TestAngle(AngleRoll);
                else { TestAngle(AngleX); TestAngle(AngleZ); }
            }

            void TestAngle(int k)
            {
                float d=DrawAngleRing(cam,model,row,k,paint);
                if(d>=nearest) return;
                hit=selected;
                nearest=d;
                kind=k;
            }
            if(blocked || hit<0) return false;
            if(paint && sceneControl==0)
                GUI.Box(new Rect(e.mousePosition.x+14,e.mousePosition.y+12,58,24),"#"+(hit+1));
            if(pick)
            {
                e.Use();
                if(!SaveSelectedDraft()) return true;
                GUI.FocusControl(null);
                Select(hit);
                editMessage="";
                if(kind==AngleX || kind==AngleZ || kind==AngleRoll)
                {
                    BeginAngle(cam,model,id,kind,e.mousePosition);
                    return true;
                }
                if(kind>=StationPlot.Handle) selectedEdge=(kind-StationPlot.Handle)/2;
                else if(kind>=StationPlot.Vertex) selectedEdge=kind-StationPlot.Vertex;
                if(StationPlot.IsDraggable(kind)) BeginHandle(cam,model,id,kind,anchor,axis,e.mousePosition);
            }
            return true;

            void Handle(Vector3 p,int k,Vector3 direction,Color tint)
            {
                if(!Project(cam,model,p,out Vector2 screen)) return;
                float dist=(screen-e.mousePosition).sqrMagnitude;
                if(dist<nearest)
                {
                    nearest=dist;
                    kind=k;
                    hit=selected;
                    anchor=p;
                    axis=direction;
                }
                if(!paint) return;
                bool hot=sceneControl!=0 ? k==sceneKind : dist<=121 && !blocked;
                Box(Dot(screen,hot?16:12),Color.black);
                Box(Dot(screen,hot?12:8),hot?Color.white:tint);
            }
        }

        private void BeginHandle(Camera camera,Transform model,int id,int kind,Vector3 point,Vector3 axis,Vector2 mouse)
        {
            Ray ray=CursorRay(camera,mouse);
            // Size and axial drags use a camera-facing plane containing the
            // axis. For section points, intersect the actual local XZ plane.
            worldToPart=model.worldToLocalMatrix*previewMotion.inverse;
            var planeNormal=kind>=StationPlot.Vertex ? Frame(draft[selected])*Vector3.up : Vector3.up;
            Vector3 normal=axis==Vector3.zero ? worldToPart.transpose.MultiplyVector(planeNormal).normalized :
                Vector3.ProjectOnPlane(ray.direction,previewMotion.MultiplyVector(model.TransformVector(axis))).normalized;
            if(Mathf.Abs(Vector3.Dot(normal,ray.direction))<.13f)
            {
                editMessage="Angle";
                return;
            }
            dragPlane=new Plane(normal,previewMotion.MultiplyPoint3x4(model.TransformPoint(point)));
            if(!dragPlane.Raycast(ray,out float t)) return;
            initialPoint=worldToPart.MultiplyPoint3x4(ray.GetPoint(t));
            press=mouse;
            sceneBefore=Capture();
            sceneKind=kind;
            localAxis=axis;
            GUIUtility.hotControl=sceneControl=id;
        }

        private void MoveHandle(Camera cam,Vector2 mouse)
        {
            if(sceneKind==AngleX || sceneKind==AngleZ || sceneKind==AngleRoll)
            {
                Turn(cam,mouse);
                return;
            }
            Vector2 delta=mouse-press;
            Vector2 cursor=delta.sqrMagnitude<1 ? press : mouse;
            Ray ray=CursorRay(cam,cursor);
            if(!dragPlane.Raycast(ray,out float t)) return;
            Vector3 move=worldToPart.MultiplyPoint3x4(ray.GetPoint(t))-initialPoint;
            if(localAxis!=Vector3.zero) move=Vector3.Project(move,localAxis);
            int i=sceneBefore.Selected;
            if(sceneKind!=StationPlot.Centre && sceneKind!=StationPlot.Axial)
                move=Quaternion.Inverse(Frame(sceneBefore.Rows[i]))*move;
            if(sceneKind!=StationPlot.Axial) move.y=0;
            var previous=draft[i];
            draft[i]=StationPlot.Move(sceneBefore.Rows,i,sceneKind,move.x,move.y,move.z);
            if(StationLoft.Validate(draft).Length!=0) draft[i]=previous;
            if(Same(draft[i],previous)) return;
            Select(i);
            previewDirty=true;
            editMessage="";
        }
    }
}
