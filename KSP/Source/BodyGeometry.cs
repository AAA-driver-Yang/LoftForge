using System;
using System.Collections.Generic;

namespace LoftForge
{
    internal enum BodyKind { Closed, Open, Tank }

    internal static class BodyGeometry
    {
        internal const int Sectors=8;
        internal const float MinWall=.001f, MaxWall=.5f;

        internal static float WallLimit(IReadOnlyList<LoftStation> rows)
        {
            float limit=MaxWall;
            foreach(var row in rows) limit=Math.Min(limit,.45f*Math.Min(row.Width,row.Height));
            return limit;
        }

        internal static MeshData Build(LoftStation[] rows,BodyKind kind,float thickness)
        {
            int Sides=StationLoft.SidesFor(rows);
            var outer=StationLoft.BuildRings(rows,Sides);
            if(kind==BodyKind.Tank) return outer;
            if(!(thickness>=MinWall && thickness<=WallLimit(rows))) throw new ArgumentOutOfRangeException(nameof(thickness));
            int count=rows.Length*Sides, end=count-Sides;
            bool closed=kind==BodyKind.Closed;
            int stride=closed ? count+2 : count;
            var points=new float[6*stride];
            Array.Copy(outer.Points,points,3*stride);
            for(int i=0;i<rows.Length;i++)
            {
                LoftStation s=rows[i];
                for(int j=0;j<Sides;j++)
                {
                    int p=3*(i*Sides+j), q=p+stride*3;
                    // Wall thickness is radial in the station plane, in metres.
                    s.Position(j,Sides,out points[q],out points[q+1],out points[q+2],thickness);
                }
            }
            int skin=(rows.Length-1)*6*Sides;
            int copy=closed ? outer.Triangles.Length : skin;
            int[] triangles=new int[copy*2+(closed ? 0 : 12*Sides)];
            Array.Copy(outer.Triangles,triangles,copy);
            for(int i=0;i<copy;i+=3)
            {
                triangles[copy+i]=stride+outer.Triangles[i];
                triangles[copy+i+1]=stride+outer.Triangles[i+2];
                triangles[copy+i+2]=stride+outer.Triangles[i+1];
            }
            if(closed)
            {
                // Recess both internal end faces along their adjacent span.
                for(int k=0;k<2;k++)
                {
                    int ring=k==0?0:end, step=k==0?Sides:-Sides;
                    int r=k==0?0:rows.Length-1;
                    var a=rows[r];
                    var b=rows[k==0?1:r-1];
                    float t=Math.Min(.4f,thickness/Math.Abs(b.Y-a.Y));
                    float fraction=rows.Length==2 && k==1 ? t/(1-t) : t;
                    for(int j=0;j<Sides;j++)
                    {
                        int p=3*(stride+ring+j);
                        for(int d=p;d<p+3;d++) points[d]+=(points[d+3*step]-points[d])*fraction;
                    }
                    int center=3*(stride+count+k);
                    points[center]=a.X+(b.X-a.X)*t;
                    points[center+1]=a.Y+(b.Y-a.Y)*t;
                    points[center+2]=a.Z+(b.Z-a.Z)*t;
                }
            }
            else
            {
                int p=copy*2;
                for(int j=0;j<Sides;j++)
                {
                    int next=(j+1)%Sides;
                    Rim(j,next);
                    Rim(end+next,end+j);
                }
                void Rim(int a,int b)
                {
                    triangles[p++]=a; triangles[p++]=b; triangles[p++]=stride+b;
                    triangles[p++]=a; triangles[p++]=stride+b; triangles[p++]=stride+a;
                }
            }
            return new MeshData(points,triangles,Sides,rows.Length);
        }

        // Each convex collider spans a sector of the wall, never the whole bore.
        internal static MeshData WallSector(MeshData shell,int a,int b,int index)
        {
            int Sides=shell.Sides, n=Sides/Sectors;
            var points=new float[(n+1)*4*3];
            var triangles=new int[24*n+12];
            int inner=shell.Points.Length/6,t=0;
            for(int j=0;j<=n;j++)
            {
                int k=(index*n+j)%Sides, v=j*4;
                for(int i=0;i<4;i++)
                {
                    int src=((i&1)==0?a:b)*Sides+k+(i>=2?inner:0);
                    Array.Copy(shell.Points,3*src,points,3*(v+i),3);
                }
                if(j==0) Quad(v,v+2,v+3,v+1);
                if(j==n) { Quad(v,v+1,v+3,v+2); break; }
                Quad(v,v+1,v+5,v+4);
                Quad(v+2,v+6,v+7,v+3);
                Quad(v,v+4,v+6,v+2);
                Quad(v+1,v+3,v+7,v+5);
            }
            void Quad(int x,int y,int z,int w)
            {
                triangles[t++]=x; triangles[t++]=y; triangles[t++]=z;
                triangles[t++]=x; triangles[t++]=z; triangles[t++]=w;
            }
            return new MeshData(points,triangles);
        }

        internal static double Volume(MeshData mesh)
        {
            var p=mesh.Points;
            var tri=mesh.Triangles;
            double total=0;
            for(int i=0;i<tri.Length;i+=3)
            {
                int a=3*tri[i],b=3*tri[i+1],c=3*tri[i+2];
                double x=p[b],y=p[b+1],z=p[b+2];
                total+=p[a]*(y*p[c+2]-z*p[c+1])+p[a+1]*(z*p[c]-x*p[c+2])+p[a+2]*(x*p[c+1]-y*p[c]);
            }
            return Math.Abs(total)/6;
        }

        internal static double Capacity(double volume,double unitsPerCubicMetre) =>
            Math.Max(.01,Math.Round(volume*unitsPerCubicMetre,2));
    }
}
