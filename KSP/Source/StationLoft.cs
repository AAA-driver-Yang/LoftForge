#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;

namespace LoftForge
{
    internal enum Transition { Linear, Smooth, EaseIn, EaseOut, EaseBoth }

    internal readonly struct LoftStation
    {
        internal readonly float Y, Width, Height, X, Z, Power;

        internal readonly float TiltX,TiltZ,Roll;
        internal bool Angled => TiltX!=0 || TiltZ!=0 || Roll!=0;
        private readonly float xx,xy,xz,zx,zy,zz;
        internal readonly SectionOutline? Outline;
        internal readonly Transition Mode; // outgoing span toward +Y

        internal LoftStation(float y, float width, float height, float x = 0f, float z = 0f, float power = 2f, SectionOutline? outline = null, Transition mode = Transition.Linear, float tiltX=0, float tiltZ=0, float roll=0)
        {
            Y = y; Width = width; Height = height; X = x; Z = z; Power = power; Outline = outline; Mode = mode;
            TiltX=tiltX; TiltZ=tiltZ; Roll=roll;
            xx=zz=1; xy=xz=zx=zy=0;
            if(tiltX==0 && tiltZ==0 && roll==0) return;
            // Local roll about Y, then tilt around X and Z. The basis is
            // shared by mesh samples, end planes and pure geometry tests.
            const double rad=Math.PI/180;
            double a=tiltX*rad,b=tiltZ*rad,c=roll*rad;
            double ca=Math.Cos(a),sa=Math.Sin(a),cb=Math.Cos(b),sb=Math.Sin(b),cc=Math.Cos(c),sc=Math.Sin(c);
            xx=(float)(cb*cc-sb*sa*sc); xy=(float)(sb*cc+cb*sa*sc); xz=(float)(-ca*sc);
            zx=(float)(cb*sc+sb*sa*cc); zy=(float)(sb*sc-cb*sa*cc); zz=(float)(ca*cc);
        }

        internal void Position(int index,int sides,out float x,out float y,out float z,float inset=0)
        {
            UnitPoint(index%sides,sides,out float u,out float v);
            u*=Width*.5f; v*=Height*.5f;
            if(inset!=0)
            {
                float scale=1-Math.Min(.9f,inset/(float)Math.Sqrt(u*u+v*v));
                u*=scale; v*=scale;
            }
            x=X+xx*u+zx*v; y=Y+xy*u+zy*v; z=Z+xz*u+zz*v;
        }

        internal float PlaneDistance(float x,float y,float z) =>
            (x-X)*(zy*xz-zz*xy)+(y-Y)*(zz*xx-zx*xz)+(z-Z)*(zx*xy-zy*xx);

        internal LoftStation WithAngles(float tiltX,float tiltZ,float roll) =>
            new LoftStation(Y,Width,Height,X,Z,Power,Outline,Mode,tiltX,tiltZ,roll);

        internal LoftStation WithDimensions(float y,float w,float h,float x,float z,float power)
        {
            return new LoftStation(y,w,h,x,z,power,Outline,Mode,TiltX,TiltZ,Roll);
        }

        // Exact cardinal points avoid amplifying trig roundoff at high powers.
        internal void Ring(int index, int sides, out float x, out float z)
        {
            UnitPoint(index%sides,sides,out x,out z);
            x=X+Width*.5f*x;
            z=Z+Height*.5f*z;
        }

        internal void UnitPoint(int j,int sides,out float x,out float z)
        {
            if(Outline!=null) { Outline.Point(j,sides,out x,out z); return; }
            double angle = 2*Math.PI*j/sides;
            double u = j % (sides/2) == sides/4 ? 0 : Math.Cos(angle);
            double v = j % (sides/2) == 0 ? 0 : Math.Sin(angle);
            x = (float)(Math.Sign(u)*Math.Pow(Math.Abs(u),2.0/Power));
            z = (float)(Math.Sign(v)*Math.Pow(Math.Abs(v),2.0/Power));
        }

        internal LoftStation WithOutline(SectionOutline? outline) =>
            new LoftStation(Y,Width,Height,X,Z,Power,outline,Mode,TiltX,TiltZ,Roll);

        internal LoftStation WithMode(Transition mode) =>
            new LoftStation(Y,Width,Height,X,Z,Power,Outline,mode,TiltX,TiltZ,Roll);

        internal LoftStation AtY(float y) =>
            new LoftStation(y,Width,Height,X,Z,Power,Outline,Mode,TiltX,TiltZ,Roll);

        internal static LoftStation Midpoint(LoftStation a, LoftStation b)
        {
            return new LoftStation((a.Y+b.Y)*0.5f, (a.Width+b.Width)*0.5f,
                (a.Height+b.Height)*0.5f, (a.X+b.X)*0.5f, (a.Z+b.Z)*0.5f, (a.Power+b.Power)*0.5f,
                a.Outline==null && b.Outline==null ? null : SectionOutline.Blend(a,b),a.Mode,
                (a.TiltX+b.TiltX)*.5f,(a.TiltZ+b.TiltZ)*.5f,(a.Roll+b.Roll)*.5f);
        }
    }

    internal static class StationLoft
    {
        internal const int MinStations=2, MaxStations=128, RenderSides=32, ColliderSides=12;
        internal const float MinLength=.25f, MaxLength=40, MaxY=80, MinGap=.02f;
        internal const float MinSize=.05f, MaxSize=12, MaxOffset=6, MinPower=1, MaxPower=10;
        // Reserve the worst case (all spans curved) before admitting more stations.
        internal static int EditLimit(int vertexBudget, int faceBudget)
        {
            int rings=Math.Min((Math.Max(2,vertexBudget)-2)/RenderSides,faceBudget/(2*RenderSides));
            return Math.Max(MinStations,Math.Min(MaxStations,1+(rings-1)/LoftCurve.Steps));
        }

        internal static float Length(IReadOnlyList<LoftStation> rows) => rows[rows.Count-1].Y-rows[0].Y;

        internal static string Resize(IReadOnlyList<LoftStation> rows,float length,out LoftStation[] result)
        {
            result=Array.Empty<LoftStation>();
            if(!InRange(length,MinLength,MaxLength)) return "LengthError";
            var resized=new LoftStation[rows.Count];
            float ratio=length/Length(rows);
            float center=(rows[0].Y+rows[rows.Count-1].Y)*.5f;
            for(int i=0;i<rows.Count;i++)
                resized[i]=rows[i].AtY(center+(i==0 ? -length/2 : i==rows.Count-1 ? length/2 : (rows[i].Y-center)*ratio));
            string error=Validate(resized);
            if(error.Length==0) result=resized;
            return error;
        }

        private static readonly CultureInfo CodecCulture = CultureInfo.InvariantCulture;

        internal static LoftStation[] Default()
        {
            return new[] { new LoftStation(-2f, 1.25f, 1.25f), new LoftStation(0f, 1.9f, 1.55f),
                new LoftStation(2f, 1.25f, 1.25f) };
        }

        internal static string Validate(IReadOnlyList<LoftStation> stations)
        {
            if (stations == null || stations.Count < MinStations || stations.Count > MaxStations)
                return "CountError";
            if(!InRange(Length(stations),MinLength-.00001f,MaxLength+.00001f)) return "LengthError";
            for (int i = 0; i < stations.Count; i++)
            {
                LoftStation s = stations[i];
                if(!InRange(s.TiltX,-65,65) || !InRange(s.TiltZ,-65,65) || !InRange(s.Roll,-180,180)) return "AngleRange";
                if (!InRange(s.Power, MinPower,MaxPower) || !InRange(s.Y,-MaxY,MaxY) || !InRange(s.Width, MinSize,MaxSize) ||
                    !InRange(s.Height, MinSize,MaxSize) || !InRange(s.X, -MaxOffset,MaxOffset) || !InRange(s.Z, -MaxOffset,MaxOffset))
                    return "RangeError";
                if (i > 0 && s.Y - stations[i-1].Y < MinGap - 0.000008f)
                    return "GapError";
            }
            return string.Empty;
        }

        // Check both neighbouring planes at every rendered cross-section.
        // A steep tilt on closely spaced stations can turn the loft inside out.
        internal static bool Folded(IReadOnlyList<LoftStation> rows)
        {
            bool check=false;
            foreach(var s in rows) check|=s.TiltX!=0 || s.TiltZ!=0;
            if(!check) return false;
            var rings=LoftCurve.Sample(rows);
            int n=SidesFor(rows);
            for(int i=1;i<rings.Length;i++)
            {
                var a=rings[i-1]; var b=rings[i];
                for(int j=0;j<n;j++)
                {
                    a.Position(j,n,out float x,out float y,out float z);
                    if(b.PlaneDistance(x,y,z)>=-1e-6f) return true;
                    b.Position(j,n,out x,out y,out z);
                    if(a.PlaneDistance(x,y,z)<=1e-6f) return true;
                }
            }
            return false;
        }

        private static bool InRange(float value, float min, float max) => value >= min && value <= max;

        private static bool LegacyEnds(IReadOnlyList<LoftStation> rows)
        {
            var a=rows[0];
            var b=rows[rows.Count-1];
            return a.Y==-2 && b.Y==2 && a.X==0 && b.X==0 && a.Z==0 && b.Z==0;
        }

        internal static string Encode(IReadOnlyList<LoftStation> stations)
        {
            string problem = Validate(stations);
            if (problem.Length != 0) throw new ArgumentException(problem);
            bool shaped = false, custom = false, detailed=false, curves=false, angled=false;
            bool extended=!LegacyEnds(stations) || stations.Count<3 || stations.Count>81;
            var modes=new char[stations.Count-1];
            for(int i=0;i<modes.Length;i++)
            {
                modes[i]=(char)('0'+(int)stations[i].Mode);
                extended|=stations[i].Mode!=Transition.Linear;
            }
            foreach (var row in stations)
            {
                angled|=row.Angled;
                extended|=row.Angled || row.Width<.15f || row.Height<.15f || row.Width>4 || row.Height>4 ||
                          Math.Abs(row.X)>1 || Math.Abs(row.Z)>1 || row.Power<1.25f || row.Power>6;
                curves |= row.Outline!=null && (row.Outline.Symmetry!=0 || row.Outline.Curved);
                detailed |= row.Outline?.Detailed==true;
                custom |= row.Outline!=null;
                shaped |= row.Power!=2f || row.Outline!=null;
            }
            shaped|=extended;
            var rows = new string[stations.Count];
            for (int i = 0; i < rows.Length; i++)
            {
                LoftStation s = stations[i];
                rows[i] = string.Join(",", Array.ConvertAll(shaped ? new[] {s.Y,s.Width,s.Height,s.X,s.Z,s.Power} : new[] {s.Y,s.Width,s.Height,s.X,s.Z},
                    v => v.ToString("R", CodecCulture)));
                if(angled) rows[i]+=","+s.TiltX.ToString("R",CodecCulture)+","+s.TiltZ.ToString("R",CodecCulture)+","+s.Roll.ToString("R",CodecCulture);
                if(s.Outline!=null) rows[i]+=","+s.Outline.Encode();
            }
            return (detailed || extended ? (angled?"v7|":curves?"v6|":detailed?"v5|":"v4|")+new string(modes)+"|" : custom ? "v3|" : shaped ? "v2|" : "v1|") + string.Join("|", rows);
        }

        internal static bool TryDecode(string encoded, out LoftStation[] stations)
        {
            stations = Array.Empty<LoftStation>();
            if (string.IsNullOrEmpty(encoded) || encoded.Length > 262144) return false;
            string[] rows = encoded.Split('|');
            bool angled=rows[0]=="v7";
            bool curves=angled || rows[0]=="v6";
            bool detailed=curves || rows[0]=="v5";
            bool extended=detailed || rows[0]=="v4";
            int start=extended ? 2 : 1;
            bool custom = extended || rows[0] == "v3";
            bool shaped = custom || rows[0] == "v2";
            if ((!shaped && rows[0] != "v1") || rows.Length < MinStations + start || rows.Length > MaxStations + start) return false;
            var result = new LoftStation[rows.Length - start];
            if(extended && rows[1].Length!=result.Length-1) return false;
            var v = new float[shaped ? 6 : 5];
            var angles=new float[3];
            for (int i = 0; i < result.Length; i++)
            {
                int mode=extended && i<result.Length-1 ? rows[1][i]-'0' : 0;
                if(mode<0 || mode>(int)Transition.EaseBoth) return false;
                string[] fields = rows[i+start].Split(',');
                if(angled)
                {
                    if(fields.Length<9) return false;
                    for(int a=0;a<3;a++)
                        if(!float.TryParse(fields[6+a],NumberStyles.Float,CodecCulture,out angles[a])) return false;
                    Array.Copy(fields,9,fields,6,fields.Length-9);
                    Array.Resize(ref fields,fields.Length-3);
                }
                SectionOutline? outline=null;
                if (fields.Length != v.Length && (!custom || !SectionOutline.TryRead(fields,out outline,detailed,curves))) return false;
                for (int j = 0; j < v.Length; j++)
                    if (!float.TryParse(fields[j], NumberStyles.Float, CodecCulture, out v[j])) return false;
                result[i] = new LoftStation(v[0],v[1],v[2],v[3],v[4],shaped ? v[5] : 2f,outline,(Transition)mode,angles[0],angles[1],angles[2]);
            }
            if ((!extended && (!LegacyEnds(result) || result.Length<3)) || Validate(result).Length != 0) return false;
            if(angled && Folded(result)) return false;
            stations = result;
            return true;
        }

        internal static int SidesFor(IReadOnlyList<LoftStation> rows)
        {
            int sides=RenderSides;
            for(int i=0;i<rows.Count;i++)
                if(rows[i].Outline?.Detailed==true) sides=Math.Max(sides,rows[i].Outline!.Resolution);
            return sides;
        }

        internal static MeshData Build(IReadOnlyList<LoftStation> stations)
        {
            string problem = Validate(stations);
            if (problem.Length != 0) throw new ArgumentException(problem);
            return BuildRings(LoftCurve.Sample(stations), SidesFor(stations));
        }

        // Split at the largest measured departure from a ruled span. Keep the
        // original spans for small profiles, including legacy P1 craft.
        internal static int[] CollisionKeys(LoftStation[] rows,int budget,out float error)
        {
            budget=Math.Max(1,Math.Min(budget,MaxStations-1));
            error=0;
            if(rows.Length<=budget+1)
            {
                var all=new int[rows.Length];
                for(int i=0;i<all.Length;i++) all[i]=i;
                return all;
            }

            var keys=new List<int>{0,rows.Length-1};
            var samples=new float[rows.Length,3*SectionOutline.Count];
            for(int i=0;i<rows.Length;i++)
                for(int j=0;j<SectionOutline.Count;j++)
                    rows[i].Position(j,SectionOutline.Count,out samples[i,3*j],out samples[i,3*j+1],out samples[i,3*j+2]);

            while(true)
            {
                float worst=0;
                int split=-1,at=-1;
                for(int k=1;k<keys.Count;k++)
                {
                    int a=keys[k-1],b=keys[k];
                    for(int i=a+1;i<b;i++)
                    {
                        float t=(rows[i].Y-rows[a].Y)/(rows[b].Y-rows[a].Y);
                        for(int j=0;j<3*SectionOutline.Count;j+=3)
                        {
                            float dx=samples[i,j]-((1-t)*samples[a,j]+t*samples[b,j]);
                            float dz=samples[i,j+1]-((1-t)*samples[a,j+1]+t*samples[b,j+1]);
                            float dy=samples[i,j+2]-((1-t)*samples[a,j+2]+t*samples[b,j+2]);
                            float d=dx*dx+dy*dy+dz*dz;
                            if(d>worst) { worst=d; split=i; at=k; }
                        }
                    }
                }
                error=(float)Math.Sqrt(worst);
                if(error<=.01f || keys.Count-1>=budget) return keys.ToArray();
                keys.Insert(at,split);
            }
        }

        internal static MeshData BuildSpan(LoftStation a, LoftStation b)
        {
            // Derived only from a previously validated design.
            return BuildRings(new[] {a,b}, a.Outline==null && b.Outline==null ? ColliderSides : SectionOutline.Count);
        }

        internal static MeshData BuildRings(IReadOnlyList<LoftStation> stations, int sides)
        {
            int n = stations.Count, firstCap = n*sides, lastCap = firstCap+1;
            var points = new float[3*(lastCap+1)];
            var tris = new int[6*n*sides];
            for (int i = 0; i < n; i++)
            {
                LoftStation s = stations[i];
                for (int j = 0; j < sides; j++)
                {
                    int p = 3*(i*sides+j);
                    s.Position(j,sides,out points[p],out points[p+1],out points[p+2]);
                }
            }
            LoftStation low = stations[0], high = stations[n-1];
            points[3*firstCap] = low.X; points[3*firstCap+1] = low.Y; points[3*firstCap+2] = low.Z;
            points[3*lastCap] = high.X; points[3*lastCap+1] = high.Y; points[3*lastCap+2] = high.Z;
            int t = 0;
            for (int i = 0; i < n-1; i++)
                for (int j = 0; j < sides; j++)
                {
                    int a = i*sides+j, b = i*sides+(j+1)%sides, c = a+sides, d = b+sides;
                    tris[t++]=a; tris[t++]=c; tris[t++]=b;
                    tris[t++]=b; tris[t++]=c; tris[t++]=d;
                }
            for (int j = 0; j < sides; j++)
            {
                int next = (j+1)%sides, last = (n-1)*sides;
                tris[t++]=firstCap; tris[t++]=j; tris[t++]=next;
                tris[t++]=lastCap; tris[t++]=last+next; tris[t++]=last+j;
            }
            return new MeshData(points,tris,sides,n);
        }
    }
}
