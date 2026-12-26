#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;

namespace LoftForge
{
    internal enum EdgeMode { Straight, Spline, BowOut, BowIn, Bezier }

    // Quarter turns identify movable extrema and cannot be deleted.
    // Render samples include every control point, even on unequal quadrants.
    internal sealed partial class SectionOutline
    {
        internal const int Count=16, Detail=64, MaxPerQuadrant=8;
        private const float Gap=.002f;
        private readonly float[] coords;
        private readonly EdgeMode[] modes;
        private readonly int[] starts;
        private readonly int[] anchors;
        internal int Size => modes.Length;
        internal bool Detailed => starts.Length!=0;
        internal int Slot(int i) => Detailed ? starts[i] : 2*i;
        internal bool IsAnchor(int i) => Detailed ? starts[i]%16==0 : i%4==0;
        internal EdgeMode Mode(int i) => modes[i];

        private SectionOutline(float[] values,EdgeMode[]? edges=null,int[]? quarters=null,ulong[]? pairs=null,int symmetry=0)
        {
            coords=values;
            modes=edges ?? new EdgeMode[values.Length/2];
            handles=pairs ?? new ulong[Size];
            Symmetry=symmetry;
            anchors=quarters ?? new[]{0,4,8,12,16};
            if(quarters==null) { starts=Array.Empty<int>(); return; }
            starts=new int[Size+1];
            for(int q=0;q<4;q++)
            {
                int first=anchors[q], count=anchors[q+1]-first;
                for(int j=0;j<count;j++) starts[first+j]=q*16+(j*16+count/2)/count;
            }
            starts[Size]=Detail;
        }

        internal static SectionOutline From(LoftStation row)
        {
            var values=new float[2*Count];
            for(int i=0;i<Count;i++) row.UnitPoint(i,Count,out values[2*i],out values[2*i+1]);
            return new SectionOutline(values);
        }

        internal static SectionOutline Blend(LoftStation a,LoftStation b,float t=.5f,int count=Count)
        {
            // Inserting an editable station retains the control layout of its
            // neighbour. Intermediate render rings only store sampled positions.
            var basis=a.Outline?.Detailed==true ? a.Outline : b.Outline;
            if(count==Count && basis?.Detailed==true)
            {
                var points=new float[2*basis.Size];
                for(int i=0;i<basis.Size;i++)
                {
                    int j=basis.Slot(i);
                    a.UnitPoint(j,Detail,out float ax,out float az);
                    b.UnitPoint(j,Detail,out float bx,out float bz);
                    points[2*i]=ax*(1-t)+bx*t;
                    points[2*i+1]=az*(1-t)+bz*t;
                }
                return new SectionOutline(points,basis.modes,basis.anchors,basis.handles);
            }
            var v=new float[2*count];
            for(int i=0;i<count;i++)
            {
                a.UnitPoint(i,count,out float ax,out float az);
                b.UnitPoint(i,count,out float bx,out float bz);
                v[2*i]=ax*(1-t)+bx*t;
                v[2*i+1]=az*(1-t)+bz*t;
            }
            return new SectionOutline(v);
        }

        internal int EdgeAt(int sample)
        {
            if(!Detailed) return sample/2;
            int pos=Array.BinarySearch(starts,sample);
            return pos>=0 ? pos : ~pos-1;
        }

        internal void Point(int index,int sides,out float x,out float z)
        {
            float f=index*(float)(Detailed?Detail:Size)/sides;
            int i=Detailed ? EdgeAt((int)f) : (int)f;
            float t=Detailed ? (f-starts[i])/(starts[i+1]-starts[i]) : f-i;
            Evaluate(i,t,out x,out z);
        }

        // Harmonic tangents, limited to the local monotone interval.
        private float Slope(int i,int axis)
        {
            int prev=(i+Size-1)%Size, next=(i+1)%Size;
            float u=(coords[2*i+axis]-coords[2*prev+axis])/(starts[prev+1]-starts[prev]);
            float v=(coords[2*next+axis]-coords[2*i+axis])/(starts[i+1]-starts[i]);
            return u*v<=0 ? 0 : 2*u*v/(u+v);
        }

        private void Evaluate(int i,float t,out float x,out float z)
        {
            int next=(i+1)%Size;
            float Axis(int axis)
            {
                float a=coords[2*i+axis], b=coords[2*next+axis];
                if(t==0) return a;
                if(modes[i]==EdgeMode.Bezier)
                {
                    float u=1-t;
                    return a+(b-a)*t*(3*u*u*Fraction(handles[i],axis)+3*u*t*Fraction(handles[i],axis+2)+t*t);
                }
                if(modes[i]==EdgeMode.Spline)
                {
                    float h=starts[i+1]-starts[i];
                    return a+(b-a)*t*t*(3-2*t)+h*t*(1-t)*((1-t)*Slope(i,axis)-t*Slope(next,axis));
                }
                if(modes[i]==EdgeMode.Straight) return a*(1-t)+b*t;
                // Quadratic control lies at the outer or inner corner of the edge box.
                bool first=(Math.Abs(a)>Math.Abs(b))==(modes[i]==EdgeMode.BowOut);
                return a+(b-a)*(first ? t*t : t*(2-t));
            }
            x=Axis(0);
            z=Axis(1);
        }

        internal SectionOutline WithMode(int edge,EdgeMode mode,bool all=false)
        {
            if(!all && modes[edge]==mode) return this;
            var copy=(EdgeMode[])modes.Clone();
            var pairs=(ulong[])handles.Clone();
            for(int i=0;i<Size;i++) if(all || edge==i)
            {
                if(mode==EdgeMode.Bezier) pairs[i]=Controls(i);
                copy[i]=mode;
            }
            return new SectionOutline(coords,copy,anchors,pairs).Mirror(edge,Symmetry);
        }

        internal bool CanSplit(int i)
        {
            int q=Slot(i)/(Detailed?16:8);
            if(anchors[q+1]-anchors[q]>=MaxPerQuadrant) return false;
            Evaluate(i,.5f,out float x,out float z);
            int k=2*((i+1)%Size);
            return Math.Abs(coords[2*i]-x)>=Gap && Math.Abs(coords[k]-x)>=Gap &&
                   Math.Abs(coords[2*i+1]-z)>=Gap && Math.Abs(coords[k+1]-z)>=Gap;
        }

        internal SectionOutline Split(int i)
        {
            if(!CanSplit(i)) return this;
            Evaluate(i,.5f,out float x,out float z);
            var points=new List<float>(coords);
            points.InsertRange(2*(i+1),new[]{x,z});
            var types=new List<EdgeMode>(modes);
            types.Insert(i+1,modes[i]);
            return Edited(points,types,i,1);
        }

        internal SectionOutline Remove(int i)
        {
            if(IsAnchor(i)) return this;
            var points=new List<float>(coords);
            points.RemoveRange(2*i,2);
            var types=new List<EdgeMode>(modes);
            types.RemoveAt(i);
            return Edited(points,types,i,-1);
        }

        private SectionOutline Edited(List<float> v,List<EdgeMode> edges,int i,int delta)
        {
            var quarters=(int[])anchors.Clone();
            for(int j=1;j<=4;j++) if(quarters[j]>i) quarters[j]+=delta;
            var pairs=new List<ulong>(handles);
            if(delta>0)
            {
                Divide(handles[i],out ulong left,out ulong right);
                pairs[i]=left;
                pairs.Insert(i+1,right);
            }
            else pairs.RemoveAt(i);
            var result=new SectionOutline(v.ToArray(),edges.ToArray(),quarters,pairs.ToArray());
            return result.Mirror(delta>0 ? i : i-1,Symmetry);
        }

        // Expand the reference box when dragging past it. Rescale normalized
        // coordinates so the remaining vertices stay fixed in metres.
        internal LoftStation MovePoint(LoftStation row,int i,float dx,float dz)
        {
            if(i<0 || i>=Size || (dx==0 && dz==0)) return row;
            float w=row.Width,h=row.Height;
            var source=this;
            if(IsAnchor(i))
            {
                int axis=Quadrant(i)%2;
                float sign=Quadrant(i)<2 ? 1 : -1;
                float old=axis==0 ? w : h;
                float target=sign*(coords[2*i+axis]*old+2*(axis==0 ? dx : dz));
                float size=Math.Min(StationLoft.MaxSize,Math.Max(old,target));
                if(size>old)
                {
                    var scaled=(float[])coords.Clone();
                    for(int j=axis;j<scaled.Length;j+=2) scaled[j]*=old/size;
                    source=new SectionOutline(scaled,modes,Detailed?anchors:null,handles,Symmetry);
                    if(axis==0) w=size; else h=size;
                }
            }
            var moved=source.Move(i,2*dx/w,2*dz/h);
            return row.WithDimensions(row.Y,w,h,row.X,row.Z,row.Power).WithOutline(moved);
        }

        internal SectionOutline Move(int i,float dx,float dz)
        {
            if(i<0 || i>=Size) return this;
            var v=(float[])coords.Clone();
            for(int j=0;j<2;j++)
            {
                int k=2*i+j;
                float a=v[(k+v.Length-2)%v.Length], b=v[(k+2)%v.Length];
                if(IsAnchor(i))
                {
                    int q=Quadrant(i);
                    if(j==q%2)
                    {
                        float sign=q<2 ? 1 : -1;
                        float limit=Math.Max(0,Math.Max(sign*a,sign*b));
                        float min=Math.Min(sign*v[k],limit+Gap);
                        v[k]=sign*Math.Min(1,Math.Max(min,sign*(v[k]+(j==0?dx:dz))));
                        continue;
                    }
                    if((Symmetry & (j==0 ? LeftRight : UpDown))!=0) continue;
                }
                float margin=Math.Min(Gap,Math.Abs(a-b)*.5f);
                v[k]=Math.Max(Math.Min(a,b)+margin,Math.Min(Math.Max(a,b)-margin,v[k]+(j==0 ? dx : dz)));
            }
            return v[2*i]==coords[2*i] && v[2*i+1]==coords[2*i+1] ? this :
                new SectionOutline(v,modes,Detailed?anchors:null,handles).Mirror(i,Symmetry);
        }

        internal string Encode()
        {
            string prefix="";
            if(Detailed)
            {
                var codes=new char[4+Size];
                for(int q=0;q<4;q++) codes[q]=(char)('0'+anchors[q+1]-anchors[q]);
                for(int i=0;i<Size;i++) codes[4+i]=(char)('0'+(int)modes[i]);
                prefix=(Symmetry!=0 || Curved ? "b"+Symmetry : "p")+new string(codes)+",";
                for(int i=0;i<Size;i++)
                    if(modes[i]==EdgeMode.Bezier) prefix+=handles[i].ToString("X16",CultureInfo.InvariantCulture)+",";
            }
            return prefix+string.Join(",",Array.ConvertAll(coords,f=>f==0?"0":f.ToString("R",CultureInfo.InvariantCulture)));
        }

        internal static bool TryRead(string[] fields,out SectionOutline? outline,bool allowDetail=false,bool allowCurves=false)
        {
            outline=null;
            string tag=fields.Length>6 ? fields[6] : "";
            bool cubic=allowCurves && tag.StartsWith("b",StringComparison.Ordinal);
            int mask=0;
            if(cubic)
            {
                if(tag.Length<2 || tag[1]<'0' || tag[1]>'3') return false;
                mask=tag[1]-'0';
                tag=tag.Substring(1);
            }
            bool detailed=cubic || (allowDetail && tag.StartsWith("p",StringComparison.Ordinal));
            int start=detailed?7:6;
            int[] q={0,4,8,12,16};
            if(detailed)
            {
                if(tag.Length<9) return false;
                for(int i=1;i<=4;i++)
                {
                    int n=tag[i]-'0';
                    if(n<1 || n>MaxPerQuadrant) return false;
                    q[i]=q[i-1]+n;
                }
                if(tag.Length!=5+q[4]) return false;
            }
            var modes=new EdgeMode[q[4]];
            var pairs=new ulong[q[4]];
            for(int i=0;detailed && i<q[4];i++)
            {
                int mode=tag[5+i]-'0';
                if(mode<0 || mode>(cubic?4:3)) return false;
                modes[i]=(EdgeMode)mode;
                if(mode!=4) continue;
                if(start>=fields.Length || fields[start].Length!=16 ||
                    !ulong.TryParse(fields[start++],NumberStyles.HexNumber,CultureInfo.InvariantCulture,out pairs[i])) return false;
            }
            if(fields.Length!=start+2*q[4]) return false;
            var v=new float[2*q[4]];
            for(int i=0;i<v.Length;i++)
                if(!float.TryParse(fields[start+i],NumberStyles.Float,CultureInfo.InvariantCulture,out v[i]) ||
                    !(v[i]>=-1 && v[i]<=1)) return false;
            for(int i=0;i<q[4];i++)
            {
                if(i==0 && v[2*i]<=0 || i==q[1] && v[2*i+1]<=0 ||
                   i==q[2] && v[2*i]>=0 || i==q[3] && v[2*i+1]>=0) return false;
                int next=2*((i+1)%q[4]);
                if((v[next]-v[2*i])*(i<q[2]?-1:1)<=0 ||
                   (v[next+1]-v[2*i+1])*(i>=q[1] && i<q[3]?-1:1)<=0) return false;
            }
            var result=new SectionOutline(v,modes,detailed?q:null,pairs,mask);
            if(mask!=0)
            {
                var mirrored=result.Mirror(0,mask);
                if(mirrored==result || mirrored.Encode()!=result.Encode()) return false;
            }
            outline=result;
            return true;
        }
    }
}
