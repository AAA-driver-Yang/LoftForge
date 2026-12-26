using System;
using System.Collections.Generic;

namespace LoftForge
{
    internal enum StationView { Top, Side, Section }

    // Coordinates in GUI points relative to plot centre. Nose right in both
    // longitudinal views. Looking forward from aft in the section view.
    internal sealed class StationPlot
    {
        internal struct Point
        {
            internal readonly float X,Y;
            internal Point(float x,float y) { X=x; Y=y; }
        }

        internal const int Centre=0, Right=1, Bottom=2, Axial=3, Vertex=10, Edge=100, Handle=200;
        // Negative ids denote the opposite width/height grips, not misses.
        internal const int RingOnly=int.MinValue;
        internal static bool IsDraggable(int kind) => kind!=RingOnly;
        internal readonly float Scale;
        private readonly StationView view;

        internal StationPlot(StationView view, IReadOnlyList<LoftStation> rows, int selected, float w,float h,float fixedScale=0)
        {
            this.view=view;
            float horizontal=view==StationView.Section ? Math.Abs(rows[selected].X)+rows[selected].Width/2 : StationLoft.Length(rows)/2;
            float vertical=view==StationView.Section ? 0 : 1;
            for(int i=0;i<rows.Count;i++)
            {
                if(view==StationView.Section && i!=selected) continue;
                var s=rows[i];
                vertical=Math.Max(vertical,view==StationView.Top ? Math.Abs(s.X)+s.Width/2 : Math.Abs(s.Z)+s.Height/2);
            }
            Scale=fixedScale>0 ? fixedScale : Math.Min((view==StationView.Section?w-32:w*.78f)/(2*horizontal),(h-32)/(2*vertical));
        }

        internal Point Project(float x,float y,float z) =>
            new Point(Scale*(view==StationView.Section ? x : y),Scale*(view==StationView.Top ? x : z));

        internal Point At(LoftStation s,int j)
        {
            if(j<0) return Project(s.X,s.Y,s.Z);
            if(view!=StationView.Section && s.Angled)
            {
                // Use the projected silhouette, not the untilted width/height.
                bool top=view==StationView.Top;
                int sign=j<StationLoft.RenderSides/2 ? 1 : -1;
                float best=float.NegativeInfinity;
                Point result=default;
                int sides=s.Outline?.Resolution ?? StationLoft.RenderSides;
                for(int k=0;k<sides;k++)
                {
                    s.Position(k,sides,out float px,out float py,out float pz);
                    float score=sign*(top?px:pz);
                    if(score>best) { best=score; result=Project(px,py,pz); }
                }
                return result;
            }
            s.Ring(j,StationLoft.RenderSides,out float x,out float z);
            return Project(x,s.Y,z);
        }

        // A line owns the nearer station. Handles have priority within their visible core.
        internal delegate void Stroke(Point a,Point b,int first,int last,int kind,bool dot);
        internal void Trace(IReadOnlyList<LoftStation> rows,int selected,Stroke emit)
        {
            const int n=StationLoft.RenderSides;
            if(view==StationView.Section)
            {
                var s=rows[selected];
                var poly=s.Outline;
                int resolution=poly?.Resolution ?? n;
                int stride=resolution>SectionOutline.Detail ? 2 : 1;
                Point Sample(int j)
                {
                    s.Ring(j,resolution,out float x,out float z);
                    return Project(x,s.Y,z);
                }
                for(int j=0;j<resolution;j++)
                {
                    int quadrant=((j+n/8)/(n/4))%4;
                    int kind=quadrant==0 ? Right : quadrant==1 ? Bottom : quadrant==2 ? -Right : -Bottom;
                    emit(Sample(j),Sample(j+1),selected,selected,poly!=null ? Edge+poly.EdgeAt(j/stride) : kind,false);
                }
                if(poly!=null)
                    for(int i=0;i<poly.Size;i++)
                        Dot(Sample(poly.Slot(i)*stride),selected,Vertex+i);
                else
                {
                    Dot(At(s,0),selected,Right);
                    Dot(At(s,n/2),selected,-Right);
                    Dot(At(s,n/4),selected,Bottom);
                    Dot(At(s,3*n/4),selected,-Bottom);
                }
                Dot(At(s,-1),selected,Centre);
                return;
            }
            int start=view==StationView.Top ? 0 : n/4;
            int axis=view==StationView.Top ? Right : Bottom;
            for(int i=0;i<rows.Count;i++)
            {
                var s=rows[i];
                emit(At(s,start),At(s,start+n/2),i,i,Centre,false);
                for(int sign=-1;sign<=1;sign+=2)
                {
                    int j=sign>0 ? start : start+n/2;
                    if(i>0)
                    {
                        int steps=LoftCurve.Divisions(rows[i-1],rows[i]);
                        Point previous=At(rows[i-1],j);
                        for(int k=1;k<=steps;k++)
                        {
                            Point end=k==steps ? At(s,j) : At(LoftCurve.Between(rows,i-1,(float)k/steps,rows[i-1].Angled || s.Angled),j);
                            int owner=k<=steps/2 ? i-1 : i;
                            emit(previous,end,steps==1?i-1:owner,steps==1?i:owner,sign*axis,false);
                            previous=end;
                        }
                    }
                    Dot(At(s,j),i,sign*axis);
                }
                Dot(At(s,-1),i,Centre);
            }
            void Dot(Point p,int i,int kind) => emit(p,p,i,i,kind,true);
        }

        internal Point Grip(LoftStation s,int edge,int end)
        {
            Point Raw(int id)
            {
                s.Outline!.Handle(edge,id,out float x,out float z);
                return Project(s.X+x*s.Width*.5f,s.Y,s.Z+z*s.Height*.5f);
            }
            var p=Raw(end);
            var other=Raw(1-end);
            // Keep both controls reachable even at a coincident tangent or knot.
            var poly=s.Outline!;
            Point Knot(int k)
            {
                s.Ring(poly.Slot((edge+k)%poly.Size),poly.Detailed?SectionOutline.Detail:StationLoft.RenderSides,out float x,out float z);
                return Project(x,s.Y,z);
            }
            Point a=Knot(0),b=Knot(1);
            float Distance2(Point q) => (p.X-q.X)*(p.X-q.X)+(p.Y-q.Y)*(p.Y-q.Y);
            if(Distance2(other)>=196 && Distance2(a)>=144 && Distance2(b)>=144) return p;
            float dx=b.X-a.X,dy=b.Y-a.Y;
            float scale=(end==0 ? 15 : -15)/Math.Max(.001f,(float)Math.Sqrt(dx*dx+dy*dy));
            return new Point(p.X-dy*scale,p.Y+dx*scale);
        }

        internal int PickGrip(LoftStation s,int edge,float x,float y)
        {
            if(view!=StationView.Section || s.Outline==null || edge>=s.Outline.Size ||
                s.Outline.Mode(edge)==EdgeMode.Straight) return -1;
            float best=64;
            int hit=-1;
            for(int end=0;end<2;end++)
            {
                Point point=Grip(s,edge,end);
                float dx=x-point.X,dy=y-point.Y;
                if(dx*dx+dy*dy>=best) continue;
                best=dx*dx+dy*dy;
                hit=Handle+2*edge+end;
            }
            return hit;
        }

        internal int Pick(IReadOnlyList<LoftStation> rows,int selected,float x,float y,out int kind)
        {
            int hit=-1,handle=0;
            float best=float.MaxValue;
            bool foundDot=false;
            Trace(rows,selected,(a,b,i,j,k,dot)=>{
                float dx=b.X-a.X,dy=b.Y-a.Y;
                float t=dot || dx*dx+dy*dy<.00001f ? 0 : Clamp(((x-a.X)*dx+(y-a.Y)*dy)/(dx*dx+dy*dy),0,1);
                float u=x-a.X-t*dx,v=y-a.Y-t*dy;
                float d=u*u+v*v;
                if(d>(dot ? 144 : 64)) return;
                if(foundDot && !dot) return;
                if(foundDot==dot && d>=best) return;
                best=d;
                foundDot=dot;
                hit=t<=.5f ? i : j;
                handle=k;
            });
            kind=handle;
            return hit;
        }

        private static float Clamp(float v,float lo,float hi) => Math.Max(lo,Math.Min(v,hi));

        internal LoftStation Drag(LoftStation[] rows,int i,int kind,float dx,float dy)
        {
            var s=rows[i];
            // Ignore sub-pixel jitter without subtracting travel from a real drag.
            float pixels=(float)Math.Sqrt(dx*dx+dy*dy);
            if(pixels<1) return s;
            float factor=1/Scale;
            dx*=factor;
            dy*=factor;
            // A 90-degree roll puts the height grips on the plan-view outline.
            // Solve for the local dimension that actually moves the silhouette.
            if(s.Angled && view!=StationView.Section && (Math.Abs(kind)==Right || Math.Abs(kind)==Bottom))
            {
                int j=(view==StationView.Top ? 0 : StationLoft.RenderSides/4)+(kind<0 ? StationLoft.RenderSides/2 : 0);
                float sign=Math.Sign(kind);
                float Extent(LoftStation station) => sign*(At(station,j).Y/Scale-(view==StationView.Top?s.X:s.Z));
                float current=Extent(s);
                float w=Extent(s.WithDimensions(s.Y,s.Width+.01f,s.Height,s.X,s.Z,s.Power))-current;
                float h=Extent(s.WithDimensions(s.Y,s.Width,s.Height+.01f,s.X,s.Z,s.Power))-current;
                bool width=w>=h;
                float target=current+sign*dy;
                float lo=StationLoft.MinSize,hi=StationLoft.MaxSize;
                for(int k=0;k<18;k++)
                {
                    float mid=(lo+hi)*.5f;
                    var test=s.WithDimensions(s.Y,width?mid:s.Width,width?s.Height:mid,s.X,s.Z,s.Power);
                    if(Extent(test)<target) lo=mid; else hi=mid;
                }
                return s.WithDimensions(s.Y,width?hi:s.Width,width?s.Height:hi,s.X,s.Z,s.Power);
            }
            return Move(rows,i,kind,view==StationView.Top ? dy : dx,view==StationView.Section ? 0 : dx,
                        view==StationView.Top ? 0 : dy, view!=StationView.Side);
        }

        // All editor paths consume the same part-local displacement from mouse-down.
        internal static LoftStation Move(LoftStation[] rows,int i,int kind,float dx,float dy,float dz,bool moveX=true)
        {
            var s=rows[i];
            float x=s.X,y=s.Y,z=s.Z,w=s.Width,h=s.Height;
            if(kind>=Handle && s.Outline!=null)
                return s.WithOutline(s.Outline.MoveHandle((kind-Handle)/2,(kind-Handle)%2,2*dx/w,2*dz/h));
            if(kind>=Edge) return s;
            if(kind>=Vertex && s.Outline!=null)
                return s.Outline.MovePoint(s,kind-Vertex,dx,dz);
            if(kind==Centre || kind==Axial)
            {
                if(dy!=0)
                {
                    int last=rows.Length-1;
                    float low=i==0 ? rows[last].Y-StationLoft.MaxLength : rows[i-1].Y+StationLoft.MinGap;
                    float high=i==last ? rows[0].Y+StationLoft.MaxLength : rows[i+1].Y-StationLoft.MinGap;
                    if(i==0) high=Math.Min(high,rows[last].Y-StationLoft.MinLength);
                    if(i==last) low=Math.Max(low,rows[0].Y+StationLoft.MinLength);
                    y=Clamp(y+dy,Math.Max(-StationLoft.MaxY,low),Math.Min(StationLoft.MaxY,high));
                }
                if(moveX && kind!=Axial) x=Clamp(x+dx,-StationLoft.MaxOffset,StationLoft.MaxOffset);
                if(kind!=Axial) z=Clamp(z+dz,-StationLoft.MaxOffset,StationLoft.MaxOffset);
            }
            else if(Math.Abs(kind)==Right)
                w=Clamp(w+2*kind*dx,StationLoft.MinSize,StationLoft.MaxSize);
            else h=Clamp(h+Math.Sign(kind)*2*dz,StationLoft.MinSize,StationLoft.MaxSize);
            return s.WithDimensions(y,w,h,x,z,s.Power);
        }
    }
}
