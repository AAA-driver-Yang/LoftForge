using System;
using System.Collections.Generic;
using System.Globalization;
using KSP.Localization;
using UnityEngine;

namespace LoftForge
{
    public sealed partial class ModuleLoftForgeFuselage
    {
        private static ModuleLoftForgeFuselage windowOwner;
        private static LoftStation? outlineClipboard;
        private static List<Preset> presets;

        private sealed class Preset
        {
            internal string Title;
            internal LoftStation[] Stations;
        }

        private static List<Preset> GetPresets()
        {
            if (presets != null) return presets;
            var results = new List<Preset>();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (GameDatabase.Instance == null) return results;
            foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes("LOFTFORGE_PRESET"))
            {
                string name = node.GetValue("name"), title = node.GetValue("title");
                if (string.IsNullOrEmpty(name) || !StationLoft.TryDecode(node.GetValue("profile"), out LoftStation[] rows)
                    || !names.Add(name)) continue;
                results.Add(new Preset {Title=string.IsNullOrEmpty(title)?name:title,Stations=rows});
                if (results.Count == 12) break;
            }
            return presets = results;
        }

        private void DrawPresets()
        {
            var available = GetPresets();
            if (available.Count == 0) return;
            for (int i = 0; i < available.Count; i += 5)
            {
                GUILayout.BeginHorizontal();
                for (int j = i; j < Math.Min(i+5,available.Count); j++)
                {
                    Preset p = available[j];
                    string label = p.Title.StartsWith("#",StringComparison.Ordinal) ? Localizer.Format(p.Title) : p.Title;
                    if (!GUILayout.Button(label)) continue;
                    Snapshot before=Capture();
                    Restore(new Snapshot {Rows=p.Stations,Selected=p.Stations.Length/2,Wall=draftWall,Paint=draftPaint});
                    Remember(before);
                }
                GUILayout.EndHorizontal();
            }
        }
        private readonly List<LoftStation> draft = new List<LoftStation>();
        private readonly List<Snapshot> undo = new List<Snapshot>();
        private readonly List<Snapshot> redo = new List<Snapshot>();
        private readonly string[] fields = new string[9];
        private bool paintLayout;
        private Rect panel = new Rect(18, 46, 700, 0);
        private float plotScale;
        private Vector2 pan,panStart;
        private const int Pan=-100;
        private bool showHandles=true;
        private int typing=-1;
        private string lengthText;
        private static readonly Transition[] Modes={Transition.Linear,Transition.Smooth,Transition.EaseIn,Transition.EaseOut,Transition.EaseBoth};
        private int ActiveSpan => Math.Min(selected,draft.Count-2);
        private int selected, selectedEdge, dragControl, dragKind;
        private Rect plotArea;
        private Vector2 dragStart;
        private Snapshot dragBefore;
        private bool editorLock;
        private StationView view;
        private StationPlot dragPlot;
        private string editMessage = "";
        private const string LockId = "LoftForge.StationEditor";
        private static readonly string[] FieldKeys = {"Axial","Width","Height","OffsetX","OffsetZ","Power"};

        private sealed class Snapshot
        {
            internal LoftStation[] Rows;
            internal int Selected, Edge;
            internal float Wall;
            internal PaintSettings Paint;
        }

        private static string L(string key, params object[] args) => Localizer.Format("#LOC_LoftForge_" + key, args);
        private bool IsEnd => selected == 0 || selected == draft.Count-1;

        [KSPEvent(guiActiveEditor = true, guiName = "#LOC_LoftForge_Edit")]
        public void EditLoftForgeStations()
        {
            if (!enableStationEditing || !HighLogic.LoadedSceneIsEditor) return;
            if (windowOwner == this) return;
            if (windowOwner != null) windowOwner.CloseStationEditor();
            windowOwner = this;
            LoadDraft();
        }

        private Snapshot Capture() => new Snapshot {Rows=draft.ToArray(),Selected=selected,Edge=selectedEdge,Wall=draftWall,Paint=draftPaint};

        private void Restore(Snapshot snapshot)
        {
            ResetView();
            previewDirty=true;
            draft.Clear();
            draft.AddRange(snapshot.Rows);
            draftWall=snapshot.Wall;
            draftPaint=snapshot.Paint;
            paintHex=null;
            SyncWallText();
            Select(Math.Min(snapshot.Selected,draft.Count-1));
            selectedEdge=snapshot.Edge;
            editMessage = "";
        }

        private static bool Same(LoftStation a, LoftStation b) =>
            a.Y==b.Y && a.Width==b.Width && a.Height==b.Height && a.X==b.X && a.Z==b.Z && a.Power==b.Power && a.TiltX==b.TiltX && a.TiltZ==b.TiltZ && a.Roll==b.Roll && a.Outline==b.Outline && a.Mode==b.Mode;

        private void Remember(Snapshot snapshot)
        {
            typing=-1;
            previewDirty=true;
            undo.Add(snapshot);
            if (undo.Count > 24) undo.RemoveAt(0);
            redo.Clear();
        }

        private void StepHistory(List<Snapshot> from, List<Snapshot> to)
        {
            if (from.Count == 0) return;
            Snapshot goal = from[from.Count-1];
            from.RemoveAt(from.Count-1);
            to.Add(Capture());
            Restore(goal);
        }

        private string apiError="";
        public bool TryPreviewJson(string json,out string error)
        {
            error="EditorBusy";
            if(windowOwner!=this || sceneControl!=0 || dragControl!=0 || painting) return false;
            if(!LoftForgeApi.Read(json,out var rows,out error)) return false;
            if(rows.Length>EditLimit){error="CountError";return false;}
            if(!SaveSelectedDraft()){error="Draft";return false;}
            Remember(Capture());
            var next=Capture();
            next.Rows=rows;
            next.Selected=rows.Length/2;
            next.Edge=0;
            Restore(next);
            editMessage="ApiPreview";
            return true;
        }

        private void LoadDraft()
        {
            ResetView();
            previewDirty=true;
            draft.Clear();
            draft.AddRange(LoadStations());
            draftWall=wallThickness;
            draftPaint=SavedPaint;
            paintHex=null;
            SyncWallText();
            Select(draft.Count/2);
            undo.Clear();
            redo.Clear();
            editMessage = "";
        }

        private void Select(int i)
        {
            typing=-1;
            if(view==StationView.Section && selected!=i) ResetView();
            if(selected!=i || draft[i].Outline==null || selectedEdge>=draft[i].Outline.Size) selectedEdge=0;
            selected = i;
            lengthText=StationLoft.Length(draft).ToString("R",CultureInfo.InvariantCulture);
            LoftStation s=draft[i];
            float[] values={s.Y,s.Width,s.Height,s.X,s.Z,s.Power,s.TiltX,s.TiltZ,s.Roll};
            for (int j=0;j<values.Length;j++)
                fields[j]=values[j].ToString("R",CultureInfo.InvariantCulture);
        }

        private bool SaveSelectedDraft(int input=-1)
        {
            if(Kind!=BodyKind.Tank && (!float.TryParse(wallText,NumberStyles.Float,CultureInfo.InvariantCulture,out float mm)
                || !(mm>=1 && mm<=500))) { editMessage="WallError"; return false; }
            if(!float.TryParse(lengthText,NumberStyles.Float,CultureInfo.InvariantCulture,out float length) ||
                !(Math.Abs(length-StationLoft.Length(draft))<.00001f))
            {
                if(editMessage!="GapError") editMessage="LengthError";
                return false;
            }
            var v = new float[9];
            for(int i=0;i<v.Length;i++)
                if (!float.TryParse(fields[i],NumberStyles.Float,CultureInfo.InvariantCulture,out v[i]))
                {
                    editMessage="NumberError";
                    return false;
                }
            LoftStation old=draft[selected], next=new LoftStation(v[0],v[1],v[2],v[3],v[4],v[5],old.Outline,old.Mode,v[6],v[7],v[8]);
            if(Same(old,next))
            {
                if(input<0) typing=-1;
                if(editMessage=="AngleRange" || editMessage=="NumberError" || editMessage=="RangeError" || editMessage=="GapError") editMessage="";
                return true;
            }
            Snapshot before=Capture();
            draft[selected]=next;
            string error=StationLoft.Validate(draft);
            if(error.Length!=0)
            {
                draft[selected]=old;
                editMessage=error;
                return false;
            }
            if(IsEnd && input==0) lengthText=StationLoft.Length(draft).ToString("R",CultureInfo.InvariantCulture);
            if(input<0 || typing!=20+input) Remember(before);
            if(input>=0) ResetView();
            typing=input<0 ? -1 : 20+input;
            previewDirty=true;
            editMessage="";
            return true;
        }

        private void Insert(bool duplicate)
        {
            if(draft.Count>=EditLimit || !SaveSelectedDraft()) return;
            int at=Math.Min(selected+1,draft.Count-1);
            LoftStation a=draft[at-1], b=draft[at], original=draft[selected];
            if(b.Y-a.Y<2f*StationLoft.MinGap-.000001f)
            {
                editMessage="GapSmall";
                return;
            }
            Snapshot before=Capture();
            LoftStation middle=LoftStation.Midpoint(a,b);
            if(a.Mode!=Transition.Linear)
                middle=LoftCurve.Between(draft,at-1,.5f,false).WithOutline(middle.Outline).WithMode(a.Mode);
            draft.Insert(at,duplicate?new LoftStation(middle.Y,original.Width,original.Height,original.X,original.Z,original.Power,original.Outline,a.Mode,original.TiltX,original.TiltZ,original.Roll):middle);
            Select(at);
            Remember(before);
            editMessage="";
        }

        private readonly List<ModuleLoftForgeFuselage> group=new List<ModuleLoftForgeFuselage>();

        private void CollectGroup()
        {
            group.Clear();
            group.Add(this);
            // A partly rebuilt group can temporarily have a one-way link.
            var ship=EditorLogic.fetch?.ship;
            if(ship!=null && (part.symmetryCounterparts==null || part.symmetryCounterparts.Count==0))
                foreach(Part candidate in ship.parts)
                {
                    if(candidate==null || candidate==part || candidate.partInfo?.name!=part.partInfo?.name ||
                        candidate.symmetryCounterparts==null || !candidate.symmetryCounterparts.Contains(part)) continue;
                    var source=candidate.FindModuleImplementing<ModuleLoftForgeFuselage>();
                    if(source!=null && source.enableStationEditing) group.Add(source);
                }
            // KSP may rebuild symmetry links when a parent assembly is copied.
            for(int i=0;i<group.Count;i++)
            {
                var mates=group[i].part.symmetryCounterparts;
                if(mates==null) continue;
                foreach(var otherPart in mates)
                {
                    if(otherPart==null || otherPart.partInfo?.name!=part.partInfo?.name) continue;
                    var other=otherPart.FindModuleImplementing<ModuleLoftForgeFuselage>();
                    if(other!=null && other.enableStationEditing && !group.Contains(other)) group.Add(other);
                }
            }
        }

        private void ApplyDraft()
        {
            if(!SaveSelectedDraft()) return;
            var values=draft.ToArray();
            if(StationLoft.Folded(values)) { editMessage="Fold"; return; }
            string encoded=StationLoft.Encode(values);
            draftWall=ClampWall(values,draftWall);
            SyncWallText();
            CollectGroup();
            foreach(var member in group)
                if(!member.EnsureGeometry()) { editMessage="ApplyError"; return; }

            bool changed=false;
            foreach(var member in group)
            {
                bool geometryChanged=!member.Matches(encoded,draftWall,member.useOxidizer);
                if(!geometryChanged && member.SavedPaint.Equals(draftPaint)) continue;
                member.SavePaint(draftPaint);
                if(geometryChanged)
                {
                    member.wallThickness=draftWall;
                    if(!member.ApplyStations(values,true)) { editMessage="ApplyError"; return; }
                }
                member.Fields.SetOriginalValue();
                changed=true;
            }
            if(changed && EditorLogic.fetch!=null)
            {
                EditorLogic.fetch.SetBackup();
                Debug.Log("[LoftForge] Committed "+bodyType+" group="+group.Count+" stations="+values.Length);
            }
            previewDirty=true;
            editMessage="Applied";
        }

        private void SetEditorLock(bool locked)
        {
            if(editorLock==locked) return;
            editorLock=locked;
            if(locked) InputLockManager.SetControlLock(ControlTypes.EDITOR_PAD_PICK_PLACE |
                ControlTypes.EDITOR_PAD_PICK_COPY | ControlTypes.EDITOR_ICON_PICK | ControlTypes.EDITOR_ICON_HOVER,LockId);
            else InputLockManager.RemoveControlLock(LockId);
        }

        private void CloseStationEditor()
        {
            painting=false;
            ReleasePreview();
            plotArea=default;
            dragControl=dragKind=0;
            dragBefore=null;
            SetEditorLock(false);
            if(windowOwner==this) windowOwner=null;
        }

        public void OnDisable() => CloseStationEditor();

        public void OnGUI()
        {
            if(windowOwner!=this) return;
            if(!HighLogic.LoadedSceneIsEditor || part==null)
            {
                CloseStationEditor();
                return;
            }
            if(!painting) HandlePlotInput();
            bool hover=DrawHangar();
            if(paintLayout!=painting)
            {
                panel.height=painting?400:0;
                paintLayout=painting;
            }
            panel=GUILayout.Window(GetInstanceID(),panel,DrawStationEditor,L("Caption"),GUILayout.Width(Mathf.Clamp(Screen.width*.45f,620f,940f)));
            panel.x=Mathf.Clamp(panel.x,0,Mathf.Max(0,Screen.width-panel.width));
            panel.y=Mathf.Clamp(panel.y,0,Mathf.Max(0,Screen.height-panel.height));
            bool capture=windowOwner==this && (sceneControl!=0 || dragControl!=0 || panel.Contains(Event.current.mousePosition));
            SetEditorLock(capture || (windowOwner==this && hover));
        }

        private bool Button(string key, bool enabled=true)
        {
            bool prior=GUI.enabled;
            GUI.enabled=prior && enabled;
            bool click=GUILayout.Button(L(key));
            GUI.enabled=prior;
            return click;
        }

        private static readonly StationView[] Views={StationView.Top,StationView.Side,StationView.Section};

        private void ResetView() { plotScale=0; pan=Vector2.zero; }

        private void DrawInput(int i)
        {
            GUILayout.Label(L(FieldKeys[i]),GUILayout.Width(142));
            bool prior=GUI.enabled;
            GUI.enabled=prior && !(i==5 && draft[selected].Outline!=null);
            string value=GUILayout.TextField(fields[i],18,GUILayout.ExpandWidth(true),GUILayout.MinWidth(104));
            GUI.enabled=prior;
            if(value!=fields[i])
            {
                fields[i]=value;
                SaveSelectedDraft(i);
            }
        }

        private static readonly string[] AngleKeys={"TiltX","TiltZ","Roll"};
        private void DrawAngles()
        {
            for(int i=0;i<3;i++)
            {
                int field=6+i;
                GUILayout.Label(L(AngleKeys[i]));
                string value=GUILayout.TextField(fields[field],14,GUILayout.Width(70));
                if(value!=fields[field])
                {
                    fields[field]=value;
                    SaveSelectedDraft(field);
                }
            }
            if(Button("ResetAngles"))
            {
                fields[6]=fields[7]=fields[8]="0";
                SaveSelectedDraft();
                GUI.FocusControl(null);
                ResetView();
            }
        }

        private void ResizeDraft(string text,bool typed)
        {
            lengthText=text;
            if(!float.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out float length))
            {
                editMessage="LengthError";
                return;
            }
            if(length==StationLoft.Length(draft)) { editMessage=""; return; }
            string error=StationLoft.Resize(draft,length,out LoftStation[] rows);
            if(error.Length!=0) { editMessage=error; return; }
            if(!typed || typing!=6) Remember(Capture());
            draft.Clear();
            draft.AddRange(rows);
            Select(selected);
            lengthText=text;
            typing=typed ? 6 : -1;
            ResetView();
            previewDirty=true;
            editMessage="";
        }

        private void DrawLength()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(L("Length"),GUILayout.Width(146));
            string text=GUILayout.TextField(lengthText,16,GUILayout.Width(110));
            if(text!=lengthText) ResizeDraft(text,true);
            int direction=GUILayout.Button("−",GUILayout.Width(40)) ? -1 : 0;
            if(GUILayout.Button("+",GUILayout.Width(40))) direction=1;
            if(direction!=0)
            {
                float length=Mathf.Clamp(StationLoft.Length(draft)+direction*.5f,StationLoft.MinLength,StationLoft.MaxLength);
                ResizeDraft(length.ToString("R",CultureInfo.InvariantCulture),false);
                GUI.FocusControl(null);
            }
            GUILayout.Label(L("LengthHint"));
            GUILayout.EndHorizontal();
        }

        private void SetMode(Transition mode,bool all)
        {
            if(!SaveSelectedDraft()) return;
            Snapshot before=Capture();
            bool changed=false;
            for(int i=0;i<draft.Count-1;i++)
            {
                if((!all && i!=ActiveSpan) || draft[i].Mode==mode) continue;
                draft[i]=draft[i].WithMode(mode);
                changed=true;
            }
            if(changed) { Remember(before); editMessage=""; }
        }

        private void DrawTransitions()
        {
            GUILayout.BeginHorizontal();
            int span=ActiveSpan;
            GUILayout.Label(L("Span",span+1,span+2));
            Transition current=draft[span].Mode;
            foreach(Transition mode in Modes)
            {
                var prior=GUI.backgroundColor;
                if(mode==current) GUI.backgroundColor=new Color(.32f,1,.82f);
                if(Button(mode.ToString())) SetMode(mode,false);
                GUI.backgroundColor=prior;
            }
            if(Button("AllSpans")) SetMode(current,true);
            GUILayout.EndHorizontal();
        }

        private static readonly EdgeMode[] EdgeModes={EdgeMode.Straight,EdgeMode.Spline,EdgeMode.BowOut,EdgeMode.BowIn,EdgeMode.Bezier};

        private void ReplaceOutline(SectionOutline next,int edge)
        {
            if(next==draft[selected].Outline || !SaveSelectedDraft()) return;
            Remember(Capture());
            draft[selected]=draft[selected].WithOutline(next);
            selectedEdge=edge;
            editMessage="";
        }

        private string pointX,pointZ;
        private int pointRow=-1,pointIndex=-1;
        private LoftStation pointState;

        private void DrawPointCoordinates()
        {
            var s=draft[selected];
            var poly=s.Outline;
            int i=selectedEdge;
            poly.Point(poly.Slot(i),poly.Detailed ? SectionOutline.Detail : StationLoft.RenderSides,out float x,out float z);
            if(pointRow!=selected || pointIndex!=i || !Same(pointState,s))
            {
                pointX=(x*s.Width*.5f).ToString("0.######",CultureInfo.InvariantCulture);
                pointZ=(z*s.Height*.5f).ToString("0.######",CultureInfo.InvariantCulture);
                pointRow=selected; pointIndex=i; pointState=s;
            }
            GUILayout.BeginHorizontal();
            GUILayout.Label(L("PointLocal",i+1));
            bool prior=GUI.enabled;
            GUILayout.Label("X"); pointX=GUILayout.TextField(pointX,16,GUILayout.Width(90));
            GUILayout.Label("Z"); pointZ=GUILayout.TextField(pointZ,16,GUILayout.Width(90));
            if(Button("SetPoint"))
            {
                if(float.TryParse(pointX,NumberStyles.Float,CultureInfo.InvariantCulture,out float px) &&
                    float.TryParse(pointZ,NumberStyles.Float,CultureInfo.InvariantCulture,out float pz) &&
                    Math.Abs(px)<=StationLoft.MaxSize*.5f && Math.Abs(pz)<=StationLoft.MaxSize*.5f)
                {
                    var row=poly.MovePoint(s,i,px-x*s.Width*.5f,pz-z*s.Height*.5f);
                    var moved=row.Outline;
                    moved.Point(moved.Slot(i),moved.Detailed ? SectionOutline.Detail : StationLoft.RenderSides,out float ax,out float az);
                    if(Math.Abs(ax*row.Width*.5f-px)<.00001f && Math.Abs(az*row.Height*.5f-pz)<.00001f)
                    {
                        if(!Same(row,s) && SaveSelectedDraft() && Same(draft[selected],s))
                        {
                            Remember(Capture());
                            draft[selected]=row;
                            Select(selected);
                            previewDirty=true;
                            editMessage="";
                        }
                        pointIndex=-1;
                    }
                    else editMessage="PointError";
                }
                else editMessage="PointError";
            }
            GUI.enabled=prior;
            GUILayout.EndHorizontal();
        }

        private void DrawEdgeTools()
        {
            var poly=draft[selected].Outline;
            selectedEdge=Math.Min(selectedEdge,poly.Size-1);
            int i=selectedEdge;
            GUILayout.BeginHorizontal();
            if(GUILayout.Button("<",GUILayout.Width(31))) selectedEdge=(i+poly.Size-1)%poly.Size;
            GUILayout.Label(L("Edge",i+1,(i+1)%poly.Size+1,poly.Size));
            if(GUILayout.Button(">",GUILayout.Width(31))) selectedEdge=(i+1)%poly.Size;
            if(Button("Split",poly.CanSplit(i)))
            {
                var next=poly.Split(i);
                ReplaceOutline(next,poly.Remap(next,i)+1);
            }
            if(Button("Drop",!poly.IsAnchor(i)))
            {
                var next=poly.Remove(i);
                ReplaceOutline(next,poly.Remap(next,i)-1);
            }
            if(Button("AllEdges")) ReplaceOutline(poly.WithMode(i,poly.Mode(i),true),i);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            foreach(int flag in new[]{SectionOutline.LeftRight,SectionOutline.UpDown})
            {
                bool on=(poly.Symmetry&flag)!=0;
                if(GUILayout.Toggle(on,L(flag==1?"MirrorX":"MirrorZ"))!=on)
                {
                    var next=poly.Mirror(i,poly.Symmetry^flag);
                    if(next==poly) editMessage="PointError";
                    else ReplaceOutline(next,poly.Remap(next,i));
                }
            }
            foreach(var mode in EdgeModes)
            {
                Color prior=GUI.backgroundColor;
                if(poly.Mode(i)==mode) GUI.backgroundColor=new Color(.32f,1,.82f);
                if(Button(mode.ToString())) ReplaceOutline(poly.WithMode(i,mode),i);
                GUI.backgroundColor=prior;
            }
            GUILayout.EndHorizontal();
        }

        private void DrawStationEditor(int windowId)
        {
            if(Event.current.type==EventType.Repaint)
                Box(new Rect(3,20,panel.width-6,panel.height-23),new Color(.075f,.11f,.15f,.97f));
            GUILayout.BeginHorizontal();
            GUILayout.Label(L("Brief",selected+1,draft.Count,EditLimit));
            showHandles=GUILayout.Toggle(showHandles,L("Handles"));
            if(Button("Fit",!painting)) ResetView();
            if(!painting && Button("ApiPaste"))
            {
                GUI.FocusControl(null);
                if(!TryPreviewJson(GUIUtility.systemCopyBuffer,out apiError)) editMessage="ApiError";
            }
            if(!painting && Button("ApiCopy") && SaveSelectedDraft())
            {
                GUIUtility.systemCopyBuffer=LoftForgeApi.Write(draft);
                editMessage="ApiCopied";
            }
            if(Button(painting?"BackShape":"Paint") && SaveSelectedDraft())
            {
                painting=!painting;
                plotArea=default;
                GUI.FocusControl(null);
            }
            GUILayout.EndHorizontal();
            if(painting)
            {
                DrawPaint();
                DrawActions();
                return;
            }
            GUILayout.BeginHorizontal();
            foreach(StationView tab in Views)
                if(Button(tab.ToString(),view!=tab) && SaveSelectedDraft()) { view=tab; ResetView(); }
            GUILayout.EndHorizontal();
            DrawToolBar();
            DrawLength();
            DrawBodyControls();
            Rect plot=GUILayoutUtility.GetRect(80f,Mathf.Clamp(Screen.height-573,103,590),GUILayout.ExpandWidth(true));
            DrawProfilePlot(plot);
            bool editingEdges=view==StationView.Section && draft[selected].Outline!=null;
            if(editingEdges) DrawEdgeTools();
            else DrawTransitions();
            if(!editingEdges) GUILayout.Label(L(view==StationView.Section ? "PointHint":"GraphHint"));
            GUILayout.Label(ToolHelp());
            if(editingEdges) DrawPointCoordinates(); else DrawPresets();

            GUILayout.BeginHorizontal();
            int first=Math.Max(0,Math.Min(selected-4,draft.Count-10));
            int target=selected;
            if(GUILayout.Button("<",GUILayout.Width(36))) target=Math.Max(0,selected-1);
            for(int i=first;i<Math.Min(first+10,draft.Count);i++)
                if(GUILayout.Button(i==selected?"["+(i+1)+"]":(i+1).ToString())) target=i;
            if(GUILayout.Button(">",GUILayout.Width(36))) target=Math.Min(draft.Count-1,selected+1);
            if(target!=selected && SaveSelectedDraft()) { GUI.FocusControl(null); Select(target); }
            GUILayout.EndHorizontal();

            for(int row=0;row<3;row++)
            {
                GUILayout.BeginHorizontal();
                DrawInput(row*2);
                DrawInput(row*2+1);
                GUILayout.EndHorizontal();
            }
            GUILayout.BeginHorizontal();
            DrawAngles();
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            var station=draft[selected];
            if(Button(station.Outline==null ? "ToPoints":"ToEllipse") && SaveSelectedDraft())
            {
                Snapshot before=Capture();
                station=draft[selected];
                draft[selected]=station.WithOutline(station.Outline==null ? SectionOutline.From(station) : null);
                view=StationView.Section;
                ResetView();
                Remember(before);
                Select(selected);
                editMessage="";
            }
            LoftStation current=draft[selected];
            double area=0;
            int sides=StationLoft.SidesFor(draft);
            current.Ring(0,sides,out float px,out float pz);
            for(int j=1;j<=sides;j++)
            {
                current.Ring(j,sides,out float x,out float z);
                area+=(px*z-pz*x)*.5;
                px=x;
                pz=z;
            }
            GUILayout.Label(L("PresetArea",area.ToString("F3",CultureInfo.InvariantCulture)));
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if(Button("Insert",draft.Count<EditLimit)) Insert(false);
            if(Button("Duplicate",draft.Count<EditLimit)) Insert(true);
            if(Button("Remove",!IsEnd && draft.Count>StationLoft.MinStations))
            {
                Snapshot before=Capture();
                draft.RemoveAt(selected);
                if(selected==draft.Count-1) draft[selected]=draft[selected].WithMode(Transition.Linear);
                Select(Math.Min(selected,draft.Count-1));
                Remember(before);
                editMessage="";
            }
            if(Button("Copy") && SaveSelectedDraft()) outlineClipboard=draft[selected];
            if(Button("Paste",outlineClipboard.HasValue) && SaveSelectedDraft())
            {
                Snapshot before=Capture();
                LoftStation here=draft[selected], copy=outlineClipboard.Value;
                draft[selected]=new LoftStation(here.Y,copy.Width,copy.Height,here.X,here.Z,copy.Power,copy.Outline,here.Mode,here.TiltX,here.TiltZ,here.Roll);
                if(!Same(here,draft[selected])) Remember(before);
                Select(selected);
                editMessage="";
            }
            GUILayout.EndHorizontal();
            DrawActions();
        }

        private void DrawActions()
        {
            GUILayout.BeginHorizontal();
            if(Button("Undo",undo.Count>0)) StepHistory(undo,redo);
            if(Button("Redo",redo.Count>0)) StepHistory(redo,undo);
            if(Button("Apply")) ApplyDraft();
            if(Button("Revert")) LoadDraft();
            if(Button("Close")) CloseStationEditor();
            GUILayout.EndHorizontal();
            GUILayout.Label(editMessage=="ApiError" ? L("ApiError",apiError) : L(string.IsNullOrEmpty(editMessage)?"Draft":editMessage));
            GUI.DragWindow(new Rect(0,0,10000,22));
        }

        private static void Box(Rect rect,Color color)
        {
            Color old=GUI.color;
            GUI.color=color;
            GUI.DrawTexture(rect,Texture2D.whiteTexture);
            GUI.color=old;
        }

        private static void Line(Vector2 a,Vector2 b,float thickness,Color color)
        {
            Vector2 d=b-a;
            if(d.sqrMagnitude<0.001f) return;
            Matrix4x4 saved=GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y,d.x)*Mathf.Rad2Deg,a);
            Box(new Rect(a.x,a.y-thickness*0.5f,d.magnitude,thickness),color);
            GUI.matrix=saved;
        }

        // Rotated IMGUI textures can otherwise bleed past a group under zoom.
        private static bool Clip(ref Vector2 a,ref Vector2 b,Vector2 size)
        {
            Vector2 d=b-a;
            float lo=0,hi=1;
            for(int axis=0;axis<2;axis++)
            {
                if(Math.Abs(d[axis])<.0001f)
                {
                    if(a[axis]<0 || a[axis]>size[axis]) return false;
                    continue;
                }
                float entry=-a[axis]/d[axis],exit=(size[axis]-a[axis])/d[axis];
                lo=Mathf.Max(lo,Mathf.Min(entry,exit));
                hi=Mathf.Min(hi,Mathf.Max(entry,exit));
                if(lo>hi) return false;
            }
            b=a+d*hi;
            a+=d*lo;
            return true;
        }

        private static Rect Dot(Vector2 p,float size) => new Rect(p.x-size/2f,p.y-size/2f,size,size);

        // Never compare window-local positions with screen positions. A drag
        // owns its original scale and station until release, even outside the plot.
        private static Vector2 ScreenPointer => new Vector2(Input.mousePosition.x,Screen.height-Input.mousePosition.y);
        private int pressFrame;

        private void UpdatePlotDrag(Vector2 move)
        {
            if(dragKind==Pan) { pan=panStart+move; return; }
            int i=dragBefore.Selected;
            LoftStation next=dragPlot.Drag(dragBefore.Rows,i,dragKind,move.x,move.y);
            if(Same(draft[i],next)) return;
            var old=draft[i];
            draft[i]=next;
            if(StationLoft.Validate(draft).Length!=0) { draft[i]=old; return; }
            Select(i);
            previewDirty=true;
            editMessage="";
        }

        private void FinishPlotDrag(bool cancel)
        {
            if(dragKind==Pan)
            {
                if(cancel) pan=panStart;
            }
            else if(dragBefore!=null)
            {
                int i=dragBefore.Selected;
                if(cancel) { draft[i]=dragBefore.Rows[i]; Select(i); previewDirty=true; }
                else if(!Same(draft[i],dragBefore.Rows[i])) Remember(dragBefore);
            }
            dragControl=dragKind=0;
            dragBefore=null;
            dragPlot=null;
        }

        // Use the most recently painted rectangle. IMGUI can return a
        // placeholder rect on consumed input events inside GUILayout.Window.
        // Capture in root GUI space. Do not hold Unity's global hotControl
        // across the nested window and the editor's other OnGUI callbacks.
        private void HandlePlotInput()
        {
            Event ev=Event.current;
            if(ev.type==EventType.Layout || sceneControl!=0) return;
            Rect area=plotArea;
            if(area.width<33 || area.height<33) return;
            if(dragControl!=0)
            {
                int button=dragKind==Pan ? 2 : 0;
                if(ev.rawType==EventType.KeyDown && ev.keyCode==KeyCode.Escape)
                {
                    FinishPlotDrag(true);
                    ev.Use();
                }
                else if((ev.rawType==EventType.MouseDrag || ev.rawType==EventType.MouseUp) && ev.button==button)
                {
                    UpdatePlotDrag(ev.mousePosition-dragStart);
                    if(ev.rawType==EventType.MouseUp) FinishPlotDrag(false);
                    if(ev.type!=EventType.Used) ev.Use();
                }
                else if(ev.type==EventType.Repaint && Time.frameCount!=pressFrame)
                {
                    if(!Application.isFocused) FinishPlotDrag(true);
                    else
                    {
                        UpdatePlotDrag(GUIUtility.ScreenToGUIPoint(ScreenPointer)-dragStart);
                        if(!Input.GetMouseButton(button)) FinishPlotDrag(false);
                    }
                }
                return;
            }
            EventType type=ev.rawType;
            if(type==EventType.ScrollWheel && plotScale>0 && area.Contains(ev.mousePosition))
            {
                float zoom=Mathf.Clamp(plotScale*Mathf.Pow(1.12f,-ev.delta.y),12,2400);
                Vector2 cursor=ev.mousePosition-area.center;
                pan=cursor-(cursor-pan)*(zoom/plotScale);
                plotScale=zoom;
                ev.Use();
            }
            else if(type==EventType.MouseDown && (ev.button==0 || ev.button==2) &&
                    area.Contains(ev.mousePosition) && dragControl==0 && sceneControl==0)
            {
                var plot=new StationPlot(view,draft,selected,area.width,area.height,plotScale);
                Vector2 p=ev.mousePosition-area.center-pan;
                int hit=plot.Pick(draft,selected,p.x,p.y,out int kind);
                int grip=plot.PickGrip(draft[selected],selectedEdge,p.x,p.y);
                if(grip>=0) { hit=selected; kind=grip; }
                if(ev.button==2)
                {
                    panStart=pan;
                    kind=Pan;
                }
                else
                {
                    if(hit<0 || !SaveSelectedDraft()) { ev.Use(); return; }
                    GUI.FocusControl(null);
                    Select(hit);
                    if(kind>=StationPlot.Edge && kind<StationPlot.Handle)
                    {
                        selectedEdge=kind-StationPlot.Edge;
                        ev.Use();
                        return;
                    }
                    if(kind>=StationPlot.Handle) selectedEdge=(kind-StationPlot.Handle)/2;
                    else if(kind>=StationPlot.Vertex) selectedEdge=kind-StationPlot.Vertex;
                    else if(view==StationView.Section && kind!=StationPlot.Centre && draft[selected].Outline!=null)
                    {
                        var outline=draft[selected].Outline;
                        int q=kind==1 ? 0 : kind==2 ? 1 : kind==-1 ? 2 : 3;
                        selectedEdge=outline.EdgeAt(q*(outline.Detailed?16:8));
                    }
                    dragBefore=Capture();
                }
                dragStart=ev.mousePosition;
                pressFrame=Time.frameCount;
                dragPlot=plot;
                dragKind=kind;
                dragControl=1;
                ev.Use();
            }
        }

        private void DrawProfilePlot(Rect area)
        {
            if(Event.current.type!=EventType.Repaint || area.width<33 || area.height<33) return;
            plotArea=new Rect(panel.position+area.position,area.size);
            var plot=dragControl!=0 ? dragPlot : new StationPlot(view,draft,selected,area.width,area.height,plotScale);
            if(plotScale==0 && view!=StationView.Section)
                pan.x=-.5f*(draft[0].Y+draft[draft.Count-1].Y)*plot.Scale;
            plotScale=plot.Scale;
            {
                GUI.BeginGroup(area);
                Color grid=new Color(.42f,.52f,.62f,.38f);
                Color shape=new Color(.39f,.83f,1f,.95f);
                Color focus=new Color(1f,.73f,.28f,1f);
                Box(new Rect(Vector2.zero,area.size),new Color(.05f,.08f,.12f,.95f));
                Vector2 origin=area.size*.5f+pan;
                for(int j=-20;j<=20;j++)
                {
                    float d=j*plot.Scale;
                    Box(new Rect(origin.x+d,0,1,area.height),grid);
                    Box(new Rect(0,origin.y+d,area.width,1),grid);
                }
                plot.Trace(draft,selected,(a,b,i,j,k,dot)=>{
                    Color col=i==selected && i==j ? focus : shape;
                    Vector2 start=origin+new Vector2(a.X,a.Y);
                    if(k>=StationPlot.Edge) col=k-StationPlot.Edge==selectedEdge ? focus : shape;
                    if(dot) Box(Dot(start,k==0?13:k==StationPlot.Vertex+selectedEdge?14:10),
                        k>=StationPlot.Vertex ? (k==StationPlot.Vertex+selectedEdge?focus:Color.green) : col);
                    else
                    {
                        Vector2 end=origin+new Vector2(b.X,b.Y);
                        if(Clip(ref start,ref end,area.size)) Line(start,end,k==StationPlot.Edge+selectedEdge?4:2,col);
                    }
                });
                var s=draft[selected];
                var poly=s.Outline;
                if(view==StationView.Section && poly!=null && selectedEdge<poly.Size && poly.Mode(selectedEdge)!=EdgeMode.Straight)
                {
                    for(int end=0;end<2;end++)
                    {
                        int k=(selectedEdge+end)%poly.Size;
                        s.Ring(poly.Slot(k),poly.Detailed?SectionOutline.Detail:StationLoft.RenderSides,out float x,out float z);
                        var endpoint=plot.Project(x,s.Y,z);
                        var grip=plot.Grip(s,selectedEdge,end);
                        Vector2 a=origin+new Vector2(endpoint.X,endpoint.Y);
                        Vector2 b=origin+new Vector2(grip.X,grip.Y),tip=b;
                        Color tint=end==0 ? new Color(1,.43f,.76f) : new Color(.72f,.58f,1);
                        if(Clip(ref a,ref b,area.size)) Line(a,b,2,tint);
                        Box(Dot(tip,13),Color.black);
                        Box(Dot(tip,10),tint);
                        Box(Dot(tip,4),Color.black);
                    }
                }
                GUI.EndGroup();
            }
        }
    }
}
