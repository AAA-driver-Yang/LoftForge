#nullable enable
using System;
using System.Collections.Generic;

namespace LoftForge
{
    internal sealed partial class SectionOutline
    {
        internal const int LeftRight=1, UpDown=2;
        internal readonly int Symmetry;
        internal bool Curved => Array.IndexOf(modes,EdgeMode.Bezier)>=0;
        internal int Resolution => Curved ? Detail*2 : Detailed ? Detail : StationLoft.RenderSides;
        internal int Quadrant(int i) => Slot(i)/(Detailed ? 16 : 8);

        // Two cubic control points as fractions of the edge's bounding box.
        // The box preserves coordinate monotonicity and follows dimension edits.
        // Four unsigned 16-bit fractions keep maximum craft profiles compact.
        private readonly ulong[] handles;
        private static float Fraction(ulong pair,int component) =>
            ((pair>>(component*16))&65535UL)/65535f;

        private static ulong Write(ulong pair,int component,float value)
        {
            int shift=16*component;
            ulong bits=(ulong)Math.Round(65535.0*Math.Min(1,Math.Max(0,value)));
            return (pair & ~(65535UL<<shift)) | (bits<<shift);
        }

        private static ulong Reverse(ulong pair) => ~((pair<<32)|(pair>>32));

        // Elevate quadratics to cubics or convert the auto Hermite tangents.
        private ulong Controls(int i)
        {
            if(modes[i]==EdgeMode.Bezier) return handles[i];
            int next=(i+1)%Size;
            ulong result=0;
            for(int axis=0;axis<2;axis++)
            {
                float a=coords[2*i+axis], b=coords[2*next+axis];
                float first=1f/3, last=2f/3;
                if(modes[i]==EdgeMode.Spline)
                {
                    float scale=(starts[i+1]-starts[i])/(3*(b-a));
                    first=Slope(i,axis)*scale;
                    last=1-Slope(next,axis)*scale;
                }
                else if(modes[i]!=EdgeMode.Straight)
                {
                    bool nearStart=(Math.Abs(a)>Math.Abs(b))==(modes[i]==EdgeMode.BowOut);
                    first=nearStart ? 0 : 2f/3;
                    last=first+1f/3;
                }
                result=Write(Write(result,axis,first),axis+2,last);
            }
            return result;
        }

        internal void Handle(int i,int end,out float x,out float z)
        {
            ulong pair=Controls(i);
            int next=(i+1)%Size;
            float At(int d)
            {
                float a=coords[2*i+d], b=coords[2*next+d];
                return a+(b-a)*Fraction(pair,2*end+d);
            }
            x=At(0); z=At(1);
        }

        internal SectionOutline MoveHandle(int i,int end,float dx,float dz)
        {
            ulong before=Controls(i), next=before;
            for(int axis=0;axis<2;axis++)
            {
                float span=coords[2*((i+1)%Size)+axis]-coords[2*i+axis];
                int d=2*end+axis;
                next=Write(next,d,Fraction(before,d)+(axis==0?dx:dz)/span);
            }
            if(next==before) return this;
            var copy=(ulong[])handles.Clone();
            copy[i]=next;
            var edges=(EdgeMode[])modes.Clone();
            edges[i]=EdgeMode.Bezier;
            return new SectionOutline(coords,edges,anchors,copy).Mirror(i,Symmetry);
        }

        // De Casteljau subdivision at t=1/2, rescaled into the two edge boxes.
        private static void Divide(ulong source,out ulong left,out ulong right)
        {
            left=right=0;
            for(int d=0;d<2;d++)
            {
                float a=Fraction(source,d), b=Fraction(source,d+2);
                float m=(3*a+3*b+1)/8;
                left=Write(Write(left,d,.5f*a/m),d+2,(2*a+b)*.25f/m);
                right=Write(Write(right,d,((a+2*b+1)*.25f-m)/(1-m)),d+2,((b+1)*.5f-m)/(1-m));
            }
        }

        // Source quadrant survives even if earlier quadrants change size.
        internal int Remap(SectionOutline target,int i)
        {
            int q=Quadrant(i);
            return target.anchors[q]+i-anchors[q];
        }

        internal SectionOutline Mirror(int sourceEdge,int mask)
        {
            if(mask==0) return Symmetry==0 ? this : new SectionOutline(coords,modes,anchors,handles);
            int source=Quadrant(sourceEdge);
            var points=new List<float>();
            var edges=new List<EdgeMode>();
            var pairs=new List<ulong>();
            var quarters=new int[5];
            for(int q=0;q<4;q++)
            {
                bool flipX=(mask&LeftRight)!=0 && ((q==0 || q==3)!=(source==0 || source==3));
                bool flipZ=(mask&UpDown)!=0 && (q<2)!=(source<2);
                int from=q^(flipX?1:0)^(flipZ?3:0);
                bool reverse=flipX!=flipZ;
                for(int j=0;j<anchors[from+1]-anchors[from];j++)
                {
                    int k=reverse ? anchors[from+1]-1-j : anchors[from]+j;
                    int point=reverse ? (k+1)%Size : k;
                    points.Add((flipX?-1:1)*coords[2*point]);
                    points.Add((flipZ?-1:1)*coords[2*point+1]);
                    edges.Add(modes[k]);
                    pairs.Add(reverse ? Reverse(handles[k]) : handles[k]);
                }
                quarters[q+1]=edges.Count;
            }
            // A point shared by reflected quadrants lies on the mirror plane.
            for(int q=0;q<4;q++)
            {
                int axis=1-q%2;
                if((mask & (axis==0 ? LeftRight : UpDown))!=0)
                    points[2*quarters[q]+axis]=0;
            }
            for(int i=0;i<edges.Count;i++)
            {
                int next=2*((i+1)%edges.Count);
                if((points[next]-points[2*i])*(i<quarters[2]?-1:1)<=0 ||
                   (points[next+1]-points[2*i+1])*(i>=quarters[1] && i<quarters[3]?-1:1)<=0)
                    return this;
            }
            return new SectionOutline(points.ToArray(),edges.ToArray(),quarters,pairs.ToArray(),mask);
        }
    }
}
