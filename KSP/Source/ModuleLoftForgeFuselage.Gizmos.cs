using UnityEngine;

namespace LoftForge
{
    public sealed partial class ModuleLoftForgeFuselage
    {
        private enum HangarMode { Scale, Tilt, Position, Section, Rotation }
        private HangarMode hangarMode;
        private static readonly string[] ToolLabels={"ToolScale","ToolTilt","ToolPosition","ToolSection","ToolRotation"};
        private const int AngleX=-10,AngleZ=-11,AngleRoll=-12;
        private static readonly Color Coral=new Color(1,.42f,.35f);
        private static readonly Color Violet=new Color(.8f,.56f,1);
        private Vector3 dragU,dragV,dragCenter;
        private float previousAngle,angleTravel;
        private bool edgeOn;

        private void DrawToolBar()
        {
            GUILayout.BeginHorizontal();
            var prior=GUI.backgroundColor;
            for(int i=0;i<ToolLabels.Length;i++)
            {
                GUI.backgroundColor=(int)hangarMode==i ? new Color(.26f,.95f,.82f) : prior;
                if(!Button(ToolLabels[i],sceneControl==0 && dragControl==0) || !SaveSelectedDraft()) continue;
                hangarMode=(HangarMode)i;
                showHandles=true;
                GUI.FocusControl(null);
                if(hangarMode==HangarMode.Section) { view=StationView.Section; ResetView(); }
                editMessage="";
            }
            GUI.backgroundColor=prior;
            GUILayout.EndHorizontal();
        }

        private string ToolHelp()
        {
            if(!showHandles) return L("ToolsOff");
            if(hangarMode==HangarMode.Section && draft[selected].Outline==null) return L("ToolConvert");
            return L(ToolLabels[(int)hangarMode]+"Hint");
        }

        // Frame = Rz * Rx * Ry. Each ring follows the rotations outside its
        // own factor. Both drawing and input remain in canonical design space.
        private static float RingAxes(LoftStation s,int kind,out Vector3 u,out Vector3 v)
        {
            var z=Quaternion.AngleAxis(s.TiltZ,Vector3.forward);
            if(kind==AngleZ) { u=Vector3.right; v=Vector3.up; return s.TiltZ; }
            if(kind==AngleX) { u=z*Vector3.up; v=z*Vector3.forward; return s.TiltX; }
            var tilt=z*Quaternion.AngleAxis(s.TiltX,Vector3.right);
            u=tilt*Vector3.right;
            v=tilt*Vector3.back;
            return s.Roll;
        }

        private float AngleRadius(Camera cam,Transform model,LoftStation row,int kind)
        {
            var center=new Vector3(row.X,row.Y,row.Z);
            var p=previewMotion.MultiplyPoint3x4(model.TransformPoint(center));
            var screen=cam.WorldToScreenPoint(p);
            float unit=(cam.ScreenToWorldPoint(screen+Vector3.right*60)-p).magnitude;
            float radius=Mathf.Max(unit,.58f*Mathf.Max(row.Width,row.Height));
            return kind==AngleZ ? radius*1.22f : radius;
        }

        // The visible ring itself is a drag target. Pick in GUI points, so
        // projected, oblique and mirrored rings have the same hit tolerance.
        private float DrawAngleRing(Camera cam,Transform model,LoftStation row,int kind,bool paint)
        {
            float angle=RingAxes(row,kind,out var u,out var v);
            var center=new Vector3(row.X,row.Y,row.Z);
            float radius=AngleRadius(cam,model,row,kind);
            Color tint=kind==AngleX?Coral:kind==AngleZ?Cyan:Violet;
            bool active=sceneControl!=0 && sceneKind==kind;
            if(active) tint=Gold;
            Vector2 mouse=Event.current.mousePosition,prev=default,tip=default;
            bool valid=false,hasTip=false;
            float best=float.PositiveInfinity;
            for(int i=0;i<=80;i++)
            {
                float a=(angle+4.5f*i)*Mathf.Deg2Rad;
                var point=center+radius*(u*Mathf.Cos(a)+v*Mathf.Sin(a));
                bool visible=Project(cam,model,point,out var pixel);
                if(i==0) {tip=pixel;hasTip=visible;}
                if(visible && valid)
                {
                    Vector2 d=pixel-prev;
                    float t=Mathf.Clamp01(Vector2.Dot(mouse-prev,d)/Mathf.Max(.00001f,d.sqrMagnitude));
                    float dist=(mouse-prev-d*t).sqrMagnitude;
                    best=Mathf.Min(best,dist);
                    if(paint) Line(prev,pixel,active||dist<49 ? 3.5f:2,tint);
                }
                valid=visible;
                prev=pixel;
            }
            if(hasTip)
            {
                float dist=(mouse-tip).sqrMagnitude;
                if(dist<144) best=dist-150;
                if(paint)
                {
                    Box(Dot(tip,16),Color.black);
                    Box(Dot(tip,12),dist<144?Color.white:tint);
                    string text=(kind==AngleX?"X ":kind==AngleZ?"Z ":"Y ")+angle.ToString("0.#")+"°";
                    float labelY=kind==AngleZ ? tip.y-36 : tip.y+12;
                    float labelX=tip.x>Screen.width-94 ? tip.x-92 : tip.x+10;
                    var label=new Rect(labelX,Mathf.Clamp(labelY,0,Screen.height-24),82,24);
                    Box(label,new Color(.045f,.065f,.09f,.96f));
                    Box(new Rect(label.x,label.y,4,label.height),tint);
                    GUI.Box(label,text);
                }
            }
            return best;
        }

        private bool CursorAngle(Camera cam,Vector2 cursor,out float degrees)
        {
            var ray=CursorRay(cam,cursor);
            Vector3 o=worldToPart.MultiplyPoint3x4(ray.origin)-dragCenter;
            Vector3 d=worldToPart.MultiplyVector(ray.direction);
            Vector3 n=Vector3.Cross(dragU,dragV);
            float denom=Vector3.Dot(n,d);
            degrees=0;
            if(Mathf.Abs(denom)<.14f*d.magnitude) return false;
            float t=-Vector3.Dot(n,o)/denom;
            Vector3 p=o+t*d;
            if(t<0 || p.sqrMagnitude<1e-9f) return false;
            degrees=Mathf.Atan2(Vector3.Dot(p,dragV),Vector3.Dot(p,dragU))*Mathf.Rad2Deg;
            return true;
        }

        private void BeginAngle(Camera cam,Transform model,int id,int kind,Vector2 mouse)
        {
            var row=draft[selected];
            RingAxes(row,kind,out dragU,out dragV);
            worldToPart=model.worldToLocalMatrix*previewMotion.inverse;
            dragCenter=new Vector3(row.X,row.Y,row.Z);
            edgeOn=!CursorAngle(cam,mouse,out previousAngle);
            angleTravel=0;
            press=mouse;
            sceneBefore=Capture();
            sceneKind=kind;
            GUIUtility.hotControl=sceneControl=id;
            editMessage=edgeOn?"EdgeOn":"";
        }

        private void Turn(Camera cam,Vector2 mouse)
        {
            if(edgeOn) angleTravel=(mouse.x-press.x)*.5f;
            else
            {
                if(!CursorAngle(cam,mouse,out float a)) return;
                angleTravel+=Mathf.DeltaAngle(previousAngle,a);
                previousAngle=a;
            }
            var row=sceneBefore.Rows[sceneBefore.Selected];
            float start=sceneKind==AngleX?row.TiltX:sceneKind==AngleZ?row.TiltZ:row.Roll;
            float limit=sceneKind==AngleRoll?180:65;
            float value=start+angleTravel;
            if(Event.current!=null && Event.current.shift) value=Mathf.Round(value/5)*5;
            value=Mathf.Clamp(value,-limit,limit);
            var next=row.WithAngles(sceneKind==AngleX?value:row.TiltX,sceneKind==AngleZ?value:row.TiltZ,
                sceneKind==AngleRoll?value:row.Roll);
            if(Same(next,draft[selected])) return;
            draft[selected]=next;
            Select(selected);
            previewDirty=true;
        }
    }
}
