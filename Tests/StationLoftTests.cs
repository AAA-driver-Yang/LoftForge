using System.Globalization;
using System.Numerics;
using LoftForge;

internal static class StationLoftTests
{
    internal static void Run()
    {
        Check(StationLoft.Build(StationLoft.Default()).Triangles.Length / 3 == 192, "Default topology changed.");
        LoftStation[] shape = {
            new LoftStation(-2, 1.25f, 1.25f),
            new LoftStation(-1, 1.8f, 1.4f, -.3f, .2f),
            new LoftStation(.3f, 1.1f, 2.2f, .4f, -.35f),
            new LoftStation(1.2f, .7f, 1.1f, .1f, .4f),
            new LoftStation(2, 1.25f, 1.25f)
        };
        var data = StationLoft.Build(shape);
        CheckMesh(data, shape);
        for(int i=0;i<shape.Length-1;i++)
        {
            var span=StationLoft.BuildSpan(shape[i],shape[i+1]);
            Check(span.Triangles.Length/3 == 48,"Unexpected span triangle count.");
            CheckMesh(span, new[] {shape[i],shape[i+1]});
        }

        CultureInfo prior=CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("de-DE");
            string saved=StationLoft.Encode(shape);
            Check(StationLoft.TryDecode(saved,out var loaded),"Culture-safe decode failed.");
            Check(saved==StationLoft.Encode(loaded),"Profile roundtrip changed values.");
            Check(StationLoft.Build(loaded).Points.SequenceEqual(data.Points),"Reload changed the geometry.");
            Check(!StationLoft.TryDecode(saved.Replace("v1|","v99|"),out _),"Unknown format accepted.");
            Check(!StationLoft.TryDecode(saved.Replace("-0.3","NaN"),out _),"Non-finite value accepted.");
        }
        finally { CultureInfo.CurrentCulture=prior; }
        var invalid=(LoftStation[])shape.Clone();
        invalid[2]=new LoftStation(-1,1,1);
        Check(StationLoft.Validate(invalid).Length!=0,"Overlapping station accepted.");
        invalid[2]=new LoftStation(-1.5f,1,1);
        Check(StationLoft.Validate(invalid).Length!=0,"Reversed station accepted.");
        invalid[2]=new LoftStation(.3f,0,1);
        Check(StationLoft.Validate(invalid).Length!=0,"Zero-width ellipse accepted.");
        invalid[2]=new LoftStation(.3f,1,1,0,float.PositiveInfinity);
        Check(StationLoft.Validate(invalid).Length!=0,"Non-finite offset accepted.");
        invalid=(LoftStation[])shape.Clone();
        invalid[0]=new LoftStation(-2,1,1,.1f,0);
        Check(StationLoft.Validate(invalid).Length==0 && StationLoft.Encode(invalid).StartsWith("v4|"),"Offset end lost.");
        invalid[0]=new LoftStation(-2,1,1,6.1f);
        Check(StationLoft.Validate(invalid).Length!=0,"Excessive offset accepted.");
        var dense=Enumerable.Range(0,8).Select(i=>new LoftStation(-2+4*i/7f, 1+i*.05f, 1.25f)).ToArray();
        CheckMesh(StationLoft.Build(dense),dense);
        CheckCustom(shape);
        CheckOrientation();
        CheckSymmetry();
        CheckEdges(shape);
        CheckCurves(shape);
        CheckBodies(shape);
        Console.WriteLine("PASS: LoftForge P1 topology, elliptical/offset profiles, collider spans, validation and persistent format");
    }

    private static void CheckOrientation()
    {
        var rows=StationLoft.Default();
        rows[0]=rows[0].WithAngles(-12,5,-15);
        rows[1]=rows[1].WithAngles(8,7,35);
        rows[2]=rows[2].WithAngles(14,-10,10);
        var sample=LoftCurve.Sample(rows);
        Check(sample.Length>3 && !StationLoft.Folded(rows),"Angle interpolation");
        foreach(var row in sample)
        for(int j=0;j<32;j++)
        {
            row.Position(j,32,out float x,out float y,out float z);
            Check(Math.Abs(row.PlaneDistance(x,y,z))<.00001,"Nonplanar tilted section");
            row.Position(j,32,out float a,out float b,out float c,.035f);
            Check(Math.Abs(new Vector3(x-a,y-b,z-c).Length()-.035f)<.00001,"Tilted wall thickness");
        }
        var rolled=new LoftStation(0,4,1,roll:90);
        rolled.Position(0,32,out float rx,out float ry,out float rz);
        Check(Math.Abs(rx)+Math.Abs(ry)+Math.Abs(rz+2)<.00001,"Roll about local Y");
        var quarter=new[]{rolled,rolled.AtY(2)};
        var topPlot=new StationPlot(StationView.Top,quarter,0,640,340);
        var topDrag=topPlot.Drag(quarter,0,-1,0,-.25f*topPlot.Scale);
        Check(Math.Abs(topDrag.Height-1.5f)<.0001 && topDrag.Width==rolled.Width,"Rolled outline drag");
        foreach(var kind in Enum.GetValues<BodyKind>())
            Check(BodyGeometry.Volume(BodyGeometry.Build(sample,kind,.04f))>0,"Tilted solid or shell volume");
        var shape=SectionOutline.From(rows[1]).WithMode(0,EdgeMode.Bezier).Mirror(0,3);
        rows[1]=rows[1].WithOutline(shape).WithMode(Transition.Smooth);
        var code=StationLoft.Encode(rows);
        Check(code.StartsWith("v7|") && StationLoft.TryDecode(code,out var loaded) &&
            StationLoft.Encode(loaded)==code && StationLoft.Build(loaded).Points.SequenceEqual(StationLoft.Build(rows).Points),"v7 roundtrip");
        Check(!StationLoft.TryDecode(code.Replace(",35,",",181,"),out _),"Invalid angle accepted");
        Check(StationLoft.Resize(rows,8,out var longer)=="" && longer[1].Roll==35,"Resize lost angle");
        Check(StationLoft.Folded(new[]{new LoftStation(0,2,2),new LoftStation(.3f,2,2,tiltX:45)}),"Folded loft accepted");
        Check(!StationPlot.IsDraggable(StationPlot.RingOnly),"Ring hit became grip");
        foreach(int k in new[]{-1,1,-2,2})
        {
            bool width=Math.Abs(k)==1;
            var changed=StationPlot.Move(rows,1,k,width?.1f*k:0,0,width?0:Math.Sign(k)*.1f);
            float gain=width?changed.Width-rows[1].Width:changed.Height-rows[1].Height;
            Check(StationPlot.IsDraggable(k) && Math.Abs(gain-.2)<.00001 && changed.Roll==35,"Signed grip "+k);
        }
        Console.WriteLine("PASS: oriented frames, shell thickness, angular subdivisions, v7 reload, folded sections and four signed grips");
    }

    private static void CheckBodies(LoftStation[] rows)
    {
        var tube=new[]{new LoftStation(-2,2,2),new LoftStation(2,2,2)};
        var open=BodyGeometry.Build(tube,BodyKind.Open,.1f);
        var closed=BodyGeometry.Build(tube,BodyKind.Closed,.1f);
        var solid=BodyGeometry.Build(tube,BodyKind.Tank,0);
        double area=16*Math.Sin(Math.PI/16);
        Check(Math.Abs(BodyGeometry.Volume(solid)-4*area)<1e-5,"Tank volume");
        Check(Math.Abs(BodyGeometry.Volume(open)-4*area*.19)<1e-5,"Open bore volume");
        Check(Math.Abs(BodyGeometry.Volume(closed)-area*(4-3.8*.81))<1e-5,"Closed shell volume");
        Check(BodyGeometry.Capacity(12,160)==1920,"Fuel capacity");
        Check(BodyGeometry.WallLimit(tube)==.5f,"Thickness limit");
        double sum=0;
        for(int i=0;i<BodyGeometry.Sectors;i++)
        {
            var sector=BodyGeometry.WallSector(open,0,1,i);
            Watertight(sector);
            sum+=BodyGeometry.Volume(sector);
            double phi=2*Math.PI*(i+.5)/BodyGeometry.Sectors;
            foreach(var p in sector.Points.Chunk(3))
                Check(p[0]*Math.Cos(phi)+p[2]*Math.Sin(phi)>.82,"Convex sector covers bore");
        }
        Check(Math.Abs(sum-BodyGeometry.Volume(open))<1e-5,"Sector volume");
        var complex=rows.Select(r=>r.WithMode(Transition.Smooth)).ToArray();
        complex[2]=complex[2].WithOutline(SectionOutline.From(complex[2]));
        foreach(var kind in Enum.GetValues<BodyKind>())
        {
            Watertight(BodyGeometry.Build(LoftCurve.Sample(complex),kind,.02f));
            Watertight(BodyGeometry.Build(tube,kind,.01f));
        }
        static void Watertight(MeshData body)
        {
            var edges=new HashSet<(int,int)>();
            var v=body.Points.Chunk(3).Select(p=>new Vector3(p[0],p[1],p[2])).ToArray();
            foreach(var t in body.Triangles.Chunk(3))
            {
                Check(Vector3.Cross(v[t[1]]-v[t[0]],v[t[2]]-v[t[0]]).LengthSquared()>1e-17f,"Zero face");
                for(int j=0;j<3;j++) Check(edges.Add((t[j],t[(j+1)%3])),"Duplicate directed edge");
            }
            Check(edges.All(e=>edges.Contains((e.Item2,e.Item1))),"Open mesh seam");
        }
        Console.WriteLine("PASS: open/closed shells, clear bore, wall sectors, integral volume and topology");
    }

    private static void CheckCurves(LoftStation[] original)
    {
        Check(StationLoft.Resize(original,12,out var rows)=="" && rows[0].Y==-6 && rows.Last().Y==6 &&
              rows[2].Y==original[2].Y*3 && rows[2].Z==original[2].Z,"Length scaling");
        Check(StationLoft.Resize(rows,float.NaN,out _)=="LengthError" && StationLoft.Resize(rows,41,out _)=="LengthError","Invalid length");
        var pair=new[]{new LoftStation(-1,1,1,1,2),new LoftStation(4,1,1,3,4)};
        Check(StationLoft.Resize(pair,10,out var longer)=="" && longer[0].Y==-3.5f && longer[1].Y==6.5f &&
              longer[0].X==1 && longer[1].Z==4,"Asymmetric resize");
        Check(StationPlot.Move(pair,0,StationPlot.Axial,0,10,0).Y==3.75f &&
              StationPlot.Move(pair,1,StationPlot.Axial,0,50,0).Y==39,"End length clamps");
        var tight=StationLoft.Default();
        tight[1]=tight[1].AtY(-1.97f);
        Check(StationLoft.Resize(tight,1,out _)=="GapError" && tight[0].Y==-2,"Shrink gap protection");
        for(int i=0;i<rows.Length-1;i++) rows[i]=rows[i].WithMode((Transition)(i+1));
        rows[2]=rows[2].WithOutline(SectionOutline.From(rows[2]));
        var rings=LoftCurve.Sample(rows);
        var mesh=StationLoft.Build(rows);
        CheckMesh(mesh,rings);
        Check(rings.Length==49 && mesh.Points.Length==3*(49*32+2),"Curved ring count");
        var text=StationLoft.Encode(rows);
        Check(text.StartsWith("v4|1234|") && StationLoft.TryDecode(text,out var copy) &&
              StationLoft.Encode(copy)==text && StationLoft.Build(copy).Points.SequenceEqual(mesh.Points),"Mixed v4 reload");
        Check(!StationLoft.TryDecode(text.Replace("1234|","1524|"),out _) &&
              !StationLoft.TryDecode(text.Replace("1234|","123|"),out _),"Bad transition code accepted");
        var controls=new[] {new LoftStation(-2,1,1),new LoftStation(-1,2,3),new LoftStation(2,3,1)};
        controls[0]=controls[0].WithMode(Transition.Smooth);
        controls[1]=controls[1].WithMode(Transition.Smooth);
        const float eps=.002f;
        float slopeA=(2-LoftCurve.Between(controls,0,1-eps).Width)/eps;
        float slopeB=(LoftCurve.Between(controls,1,eps).Width-2)/(3*eps);
        Check(Math.Abs(slopeA-slopeB)<.001f && slopeA>.1f,"Shared physical slope on unequal spans");
        foreach(var mode in Enum.GetValues<Transition>())
        {
            controls[0]=controls[0].WithMode(mode);
            float prev=1;
            for(int j=1;j<=100;j++)
            {
                float width=LoftCurve.Between(controls,0,j/100f).Width;
                Check(width>=prev-.000001f && width<=2.000001f,"Width overshoot");
                prev=width;
            }
            float mid=LoftCurve.Between(controls,0,.5f).Width;
            if(mode==Transition.EaseIn) Check(mid<1.5f,"Ease in");
            if(mode==Transition.EaseOut) Check(mid>1.5f,"Ease out");
        }
        var dense=Enumerable.Range(0,128).Select(i=>new LoftStation(-20+40f*i/127,12,.05f,
            0,0,10,null,Transition.Smooth)).ToArray();
        var max=StationLoft.Build(dense);
        Check(max.Points.Length==48802*3 && max.Triangles.Length==97600*3 && max.Triangles.Max()<65535,"Worst case budget");
        Console.WriteLine("PASS: length, unequal spans, transitions, outline, v4, maximum mesh budget");
    }

    private static void CheckSymmetry()
    {
        var rows=StationLoft.Default();
        var raw=SectionOutline.From(rows[1]).Split(0).Remove(7).Remove(9);
        static void Symmetric(SectionOutline p,int flags)
        {
            for(int i=0;i<128;i++)
            {
                p.Point(i,128,out float x,out float z);
                p.Point((192-i)%128,128,out float a,out float b);
                if((flags&1)!=0) Check(Math.Abs(x+a)+Math.Abs(z-b)<.00001,"X symmetry");
                p.Point((128-i)%128,128,out a,out b);
                if((flags&2)!=0) Check(Math.Abs(x-a)+Math.Abs(z+b)<.00001,"Z symmetry");
            }
        }
        for(int mask=1;mask<=3;mask++)
        for(int q=0;q<4;q++)
        {
            int i=raw.EdgeAt(16*q)+1;
            var mirrored=raw.Mirror(i,mask);
            int edge=raw.Remap(mirrored,i);
            Check(mirrored.Quadrant(edge)==q,"Mirror selection moved");
            var moved=mirrored.Move(edge,.01f,.02f).WithMode(edge,EdgeMode.BowIn);
            Symmetric(moved,mask);
            var shape=moved.MoveHandle(edge,1,.025f,-.045f);
            if(!shape.Curved) shape=moved.MoveHandle(edge,1,-.025f,.045f);
            Check(shape.Curved,"Bezier conversion");
            Symmetric(shape,mask);
            var split=shape.Split(edge);
            int n=mask==3?4:2;
            Check(split.Size==shape.Size+n,"Linked split");
            Symmetric(split,mask);
            var removed=split.Remove(shape.Remap(split,edge)+1);
            Check(removed.Size==shape.Size,"Linked remove");
            Symmetric(removed,mask);
            Check(shape.Mirror(edge,0).Symmetry==0,"Unlock");
            rows[1]=rows[1].WithOutline(shape);
            var code=StationLoft.Encode(rows);
            Check(code.StartsWith("v6|") && StationLoft.TryDecode(code,out var loaded) &&
                  StationLoft.Encode(loaded)==code,"v6 mirror reload");
            Check(!StationLoft.TryDecode(code.Replace("v6|","v5|"),out _),"v5 accepted custom handles");
            Check(!StationLoft.TryDecode(code.Replace(",b"+mask,",b9"),out _),"Invalid symmetry mask");
            var plot=new StationPlot(StationView.Section,rows,1,1250,950);
            var tip=plot.Grip(rows[1],edge,0);
            int kind=plot.PickGrip(rows[1],edge,tip.X,tip.Y);
            Check(kind==StationPlot.Handle+2*edge,"Handle hit");
            var drag=plot.Drag(rows,1,kind,q==0||q==3?-20:20,q<2?15:-15);
            Symmetric(drag.Outline!,mask);
            Check(StationLoft.Build(rows).Sides==128,"Curve density");
        }
        var max=SectionOutline.From(rows[0]);
        for(int j=15;j>=0;j--) max=max.Split(j);
        max=max.WithMode(0,EdgeMode.Bezier,true).Mirror(0,3);
        var many=Enumerable.Range(0,128).Select(i=>new LoftStation(i*.2f,1.3f,2.1f,outline:max)).ToArray();
        Check(max.Size==32 && StationLoft.TryDecode(StationLoft.Encode(many),out _),"Maximum v6 profile");
        var almostFlat=SectionOutline.From(rows[0]).WithMode(0,EdgeMode.Bezier);
        var extreme=almostFlat.MoveHandle(0,0,-5,5).MoveHandle(0,1,-5,5);
        rows[0]=rows[0].WithOutline(extreme);
        var handles=new StationPlot(StationView.Section,rows,0,640,350);
        for(int k=0;k<2;k++)
        {
            var point=handles.Grip(rows[0],0,k);
            Check(handles.PickGrip(rows[0],0,point.X,point.Y)==StationPlot.Handle+k,"Coincident handle selection");
        }
        var piece=almostFlat.MoveHandle(0,0,-.011f,.18f);
        var divided=piece.Split(0);
        Check(divided.Size==17 && divided.Mode(1)==EdgeMode.Bezier,"Cubic split");
        for(int j=0;j<=4;j++)
        {
            piece.Point(j,64,out float x,out float z);
            int sample=j<=2 ? j*3 : 6+(j-2)*3;
            divided.Point(sample,128,out float u,out float v);
            Check(Math.Abs(x-u)+Math.Abs(z-v)<.00002f,"Cubic subdivision moved curve");
        }
        Console.WriteLine("PASS: both axes from every quadrant, linked edits, handle picks, v6 roundtrip and limits");
    }

    private static void CheckEdges(LoftStation[] rows)
    {
        var stations=rows.Select(r=>r.WithMode(Transition.Smooth)).ToArray();
        var poly=SectionOutline.From(stations[2]);
        var original=poly.Encode();
        for(int i=15;i>=1;i--) if(!poly.IsAnchor(i)) poly=poly.Remove(i);
        Check(poly.Size==4 && poly.Remove(0)==poly,"Protected anchors");
        for(int i=0;i<4;i++) poly=poly.WithMode(i,(EdgeMode)i);
        var points=new HashSet<(float,float)>();
        foreach(var type in Enum.GetValues<EdgeMode>())
        {
            var trial=poly.WithMode(0,type);
            if(type==EdgeMode.Bezier) trial=trial.MoveHandle(0,0,-.16f,0);
            trial.Point(4,64,out float x,out float z);
            Check(points.Add((x,z)),"Edge type had no effect");
        }
        var prior=poly;
        poly=poly.Split(3);
        Check(poly.Size==5 && poly.Mode(4)==EdgeMode.BowIn && prior.Size==4,"Split closing edge");
        var asymmetric=poly;
        for(int j=0;j<3;j++)
            for(int i=poly.Size-1;i>=0;i--) poly=poly.Split(i);
        Check(poly.Size==32 && !poly.CanSplit(0),"Control budget");
        Check(original==SectionOutline.From(stations[2]).Encode(),"Edited original");
        stations[1]=stations[1].WithOutline(asymmetric);
        stations[2]=stations[2].WithOutline(poly);
        var plot=new StationPlot(StationView.Section,stations,1,950,950);
        var row=stations[1];
        row.Ring(asymmetric.Slot(4),64,out float vx,out float vz);
        var p=plot.Project(vx,row.Y,vz);
        Check(plot.Pick(stations,1,p.X,p.Y,out int kind)==1 && kind==StationPlot.Vertex+4,"Uneven point hit");
        row.Ring(8,64,out vx,out vz);
        p=plot.Project(vx,row.Y,vz);
        Check(plot.Pick(stations,1,p.X,p.Y,out kind)==1 && kind==StationPlot.Edge,"Edge hit");
        var code=StationLoft.Encode(stations);
        Check(code.StartsWith("v5|") && StationLoft.TryDecode(code,out var loaded) &&
            StationLoft.Encode(loaded)==code && StationLoft.Build(loaded).Points.SequenceEqual(StationLoft.Build(stations).Points),"v5 reload");
        Check(!StationLoft.TryDecode(code.Replace(",p1112",",p1119"),out _),"Illegal quadrant read");
        Check(!StationLoft.TryDecode(code.Replace("v5|","v4|"),out _),"Legacy decoder read v5");
        var sampled=LoftCurve.Sample(stations);
        CheckMesh(StationLoft.Build(stations),sampled);
        foreach(var kindOfBody in Enum.GetValues<BodyKind>())
        {
            var shell=BodyGeometry.Build(sampled,kindOfBody,.01f);
            Check(shell.Sides==64 && BodyGeometry.Volume(shell)>0,"Detailed shell");
        }
        var dense=Enumerable.Range(0,128).Select(i=>new LoftStation(i*.1f,1.4f,1.15f,
            outline:poly,mode:Transition.Smooth)).ToArray();
        Check(StationLoft.TryDecode(StationLoft.Encode(dense),out var decoded),"128 detailed station reload");
        var full=BodyGeometry.Build(LoftCurve.Sample(decoded),BodyKind.Closed,.025f);
        Check(full.Rings==1525 && full.Sides==64 && full.Points.Length/3==195204 &&
              full.Triangles.Length/3==390400 && full.Triangles.All(x=>x>=0 && x<195204),
              "Maximum detailed closed shell");
        var all=asymmetric.WithMode(0,EdgeMode.BowIn,true);
        Check(Enumerable.Range(0,all.Size).All(i=>all.Mode(i)==EdgeMode.BowIn) &&
              asymmetric.Mode(0)==EdgeMode.Straight,"All edge types must be applied immutably");
        Check(!StationLoft.TryDecode(code.Replace(",p11120",",p11129"),out _),"Illegal edge type read");
        Console.WriteLine("PASS: variable 4–32 point closed polygons, all edge types, picking, mixed v5 persistence and shell geometry");
    }

    private static void CheckCustom(LoftStation[] original)
    {
        var rows=(LoftStation[])original.Clone();
        var s=rows[2];
        rows[2]=s.WithOutline(SectionOutline.From(s));
        var plot=new StationPlot(StationView.Section,rows,2,600,420);
        for(int q=0;q<4;q++)
        {
            var at=plot.At(rows[2],8*q);
            Check(plot.Pick(rows,2,at.X,at.Y,out int k)==2 && k==StationPlot.Vertex+4*q,"Extreme vertex pick");
            var changed=plot.Drag(rows,2,k,q==2?-6:6,q==3?-6:6);
            var end=plot.At(changed,8*q);
            Check(Math.Abs(end.X-at.X-(q==2?-6:6))<.001 && Math.Abs(end.Y-at.Y-(q==3?-6:6))<.001,"Extreme drag");
            for(int j=0;j<32;j+=2) if(j!=8*q)
            {
                var a=plot.At(rows[2],j); var b=plot.At(changed,j);
                Check(Math.Abs(a.X-b.X)+Math.Abs(a.Y-b.Y)<.001,"Other vertices moved");
            }
            var pair=new[]{changed.AtY(-1),changed.AtY(1)};
            Check(StationLoft.TryDecode(StationLoft.Encode(pair),out _),"Extreme reload");
            var mirrored=changed.Outline!.Mirror(4*q,3);
            var symmetric=changed.WithOutline(mirrored);
            var result=mirrored.MovePoint(symmetric,4*q,.02f,.02f);
            result.Ring(q,4,out float x,out float z);
            result.Ring((q+2)%4,4,out float ox,out float oz);
            Check(result.Outline!.Symmetry==3 && Math.Abs(x+ox-2*s.X)<1e-5f &&
                Math.Abs(z+oz-2*s.Z)<1e-5f && (q%2==0?z==s.Z:x==s.X),"Mirror-axis drag");
            var code=StationLoft.Encode(new[]{result.AtY(-1),result.AtY(1)});
            Check(LoftForgeApi.TryExport(code,out string json) &&
                LoftForgeApi.TryCompile(json,out string savedCode,out _) && savedCode==code,"Mirrored extreme JSON");
        }
        Console.WriteLine("PASS: four movable extrema, neighbour positions, mirror axes and JSON");
        var handle=plot.At(rows[2],4);
        Check(plot.Pick(rows,2,handle.X,handle.Y,out int kind)==2 && kind==StationPlot.Vertex+2,"Vertex not picked");
        var moved=plot.Drag(rows,2,kind,-15,9);
        var next=plot.At(moved,4);
        Check(next.X<handle.X && next.Y>handle.Y && plot.At(rows[2],4).Equals(handle),"Mutable undo or reversed vertex");
        rows[2]=moved;
        CheckMesh(StationLoft.Build(rows),rows);
        var raw=StationLoft.Encode(rows);
        Check(raw.StartsWith("v3|") && StationLoft.TryDecode(raw,out var loaded) &&
              StationLoft.Build(loaded).Points.SequenceEqual(StationLoft.Build(rows).Points),"Mixed v3 reload drift");
        Check(!StationLoft.TryDecode(raw.Replace(",1,0,",",9,0,"),out _),"Broken polygon accepted");
        var dragged=StationPlot.Move(rows,2,StationPlot.Axial,3,-5,4);
        Check(dragged.X==s.X && dragged.Z==s.Z && Math.Abs(dragged.Y+.98f)<1e-5f,"Axial handle drift");
        foreach(float power in new[]{1.25f,2,6})
        {
            var ring=new LoftStation(0,1,1,0,0,power);
            var outline=SectionOutline.From(ring);
            for(int i=1;i<16;i++)
            {
                outline=outline.Move(i,10,-10);
                rows[2]=ring.WithOutline(outline);
                Check(StationLoft.TryDecode(StationLoft.Encode(rows),out _),"Constrained control rejected");
                CheckMesh(StationLoft.Build(rows),rows);
            }
        }
        var dense=Enumerable.Range(0,64).Select(i=>new LoftStation(-2+4f*i/63,1.1f,2.2f,0,0,2,moved.Outline)).ToArray();
        var saved=StationLoft.Encode(dense);
        Check(saved.Length>2048 && StationLoft.TryDecode(saved,out var decoded) &&
              StationLoft.Build(decoded).Points.SequenceEqual(StationLoft.Build(dense).Points),"Large v3 profile lost");
        Console.WriteLine("PASS: 16-point control, monotone bounds, immutable history, mixed and dense v3 profiles");
    }

    internal static void CheckPlot(LoftStation[] rows)
    {
        static bool Near(float a,float b)=>Math.Abs(a-b)<.00001f;
        var mesh=StationLoft.Build(rows);
        CheckMesh(mesh,rows);
        var s=rows[2];
        Check(s.Power==4 && mesh.Points[3*68]>.85f,"Boxy shoulder missing");
        var saved=StationLoft.Encode(rows);
        Check(saved.StartsWith("v2|") && StationLoft.TryDecode(saved,out var copy) &&
            StationLoft.Build(copy).Points.SequenceEqual(mesh.Points),"Shape persistence");
        foreach(var view in Enum.GetValues<StationView>())
        {
            var plot=new StationPlot(view,rows,2,510,208);
            float scale=plot.Scale;
            var c=plot.At(s,-1);
            bool top=view==StationView.Top, section=view==StationView.Section;
            Check(Near(c.X/scale,section?.4f:.3f) && Near(c.Y/scale,top?.4f:-.35f),"Centre orientation");
            for(int j=0;j<32;j++)
            {
                int k=3*(64+j);
                var pt=plot.At(s,j);
                Check(Near(pt.X/scale,mesh.Points[k+(section?0:1)]) &&
                    Near(pt.Y/scale,mesh.Points[k+(top?0:2)]),"Projection disagrees with mesh");
            }
            var pixelMove=plot.Drag(rows,2,0,5,7);
            var tracked=plot.At(pixelMove,-1);
            Check(Math.Abs(tracked.X-c.X-5)<.0001f && Math.Abs(tracked.Y-c.Y-7)<.0001f,
                "Pointer and handle diverged");
            Check(plot.Pick(rows,2,c.X+4,c.Y-2,out int kind)==2 && kind==0,"Centre hit");
            Check(plot.Pick(rows,2,500,500,out _)==-1,"Empty space");
            var magnified=new StationPlot(view,rows,2,510,208,scale*4);
            var handle=magnified.At(s,-1);
            Check(magnified.Pick(rows,2,handle.X+9,handle.Y,out int zoomKind)==2 && zoomKind==0,"Hit radius varies with zoom");
            var zoomDrag=magnified.Drag(rows,2,0,0,.2f*magnified.Scale);
            Check(Near(zoomDrag.X,top?.6f:.4f) && Near(zoomDrag.Z,top?-.35f:-.15f),"Scaled drag drift");
            Check(plot.Drag(rows,2,0,.2f,.2f).Equals(s) && plot.Drag(rows,2,1,0,0).Equals(s),"Click jitter");
            if(!section)
            {
                foreach(int end in new[]{0,rows.Length-1})
                {
                    var marker=plot.At(rows[end],-1);
                    Check(plot.Pick(rows,2,marker.X,marker.Y,out int k)==end && k==0,"End pickup");
                    var adjusted=plot.Drag(rows,end,k,12,18);
                    var pt=plot.At(adjusted,-1);
                    Check(Math.Abs(pt.X-marker.X-12)<.0001 && Math.Abs(pt.Y-marker.Y-18)<.0001,"End drag drift");
                    var changed=rows.ToArray();
                    changed[end]=adjusted;
                    string code=StationLoft.Encode(changed);
                    Check(code.StartsWith("v4|") && StationLoft.TryDecode(code,out var other) &&
                          other[end].Equals(adjusted) && other[2].Equals(rows[2]),"End persistence");
                    CheckMesh(StationLoft.Build(changed),changed);
                }
            }
            var moved=plot.Drag(rows,2,0,0,.2f*scale);
            Check(Near(moved.X,top?.6f:.4f) && Near(moved.Z,top?-.35f:-.15f),"Vertical delta");
            moved=plot.Drag(rows,2,0,1000,0);
            Check(section ? moved.X==6 : Near(moved.Y,1.18f),"Horizontal limit");
            int jEdge=top||section ? 0 : 8;
            var edge=plot.At(s,jEdge);
            Check(plot.Pick(rows,2,edge.X,edge.Y,out kind)==2 && kind==(top||section?1:2),"Edge hit");
            float delta=.1f*scale;
            var resized=plot.Drag(rows,2,kind,section?delta:0,section?0:delta);
            Check(Near(resized.Width,top||section?1.3f:1.1f) && Near(resized.Height,top||section?2.2f:2.4f)
                && resized.Power==4 && resized.X==s.X && resized.Z==s.Z,"Resize drift");
            if(section)
            {
                var arc=plot.At(s,29);
                Check(plot.Pick(rows,2,arc.X,arc.Y,out kind)==2 && kind==1,"Contour hit");
            }
            else
            {
                var prev=plot.At(rows[1],jEdge);
                Check(plot.Pick(rows,2,.6f*edge.X+.4f*prev.X,.6f*edge.Y+.4f*prev.Y+2,out kind)==2
                    && kind==(top?1:2),"Outline near station");
            }
        }
        Check(StationLoft.EditLimit(48802,97600)==128 && StationLoft.EditLimit(1186,4096)==4 &&
              StationLoft.EditLimit(2050,1024)==2 && StationLoft.EditLimit(int.MaxValue,int.MaxValue)==128,"Mesh limits");
        foreach(int n in new[]{8,12,16,32,64,81,128,129})
        {
            var dense=Enumerable.Range(0,n).Select(i=>new LoftStation(-2+4f*i/(n-1),1.1f,2.2f,0,0,4)).ToArray();
            if(n==129) { Check(StationLoft.Validate(dense)=="CountError","Cap"); continue; }
            Check(StationLoft.TryDecode(StationLoft.Encode(dense),out _),"Dense reload");
            CheckMesh(StationLoft.Build(dense),dense);
            int[] keys=StationLoft.CollisionKeys(dense,12,out float residual);
            Check(keys.Length<=13 && keys[0]==0 && keys.Last()==n-1 && residual<.0001f,"Straight hull budget");
            if(n>13)
            {
                dense[n/2]=new LoftStation(dense[n/2].Y,3,2);
                keys=StationLoft.CollisionKeys(dense,12,out residual);
                Check(keys.Contains(n/2) && residual<.001f,"Hull missed a local shoulder");
            }
            var timer=System.Diagnostics.Stopwatch.StartNew();
            for(int repeat=0;repeat<1000;repeat++)
            {
                StationLoft.Build(dense);
                for(int i=1;i<keys.Length;i++) StationLoft.BuildSpan(dense[keys[i-1]],dense[keys[i]]);
            }
            Console.WriteLine($"{n} stations, 1000 hull + span builds: {timer.Elapsed.TotalMilliseconds:F1} ms");
        }
        Console.WriteLine("PASS: Offset cabin projection, picking, drag, v2, station budget");
    }

    private static void CheckMesh(MeshData mesh, LoftStation[] stations)
    {
        var p=mesh.Points.Chunk(3).Select(v=>new Vector3(v[0],v[1],v[2])).ToArray();
        var edges=new Dictionary<(int,int),(int N,int Balance)>();
        var sides=(p.Length-2)/stations.Length;
        for(int i=0;i<stations.Length;i++)
        {
            LoftStation s=stations[i];
            if(s.Outline!=null)
            {
                for(int q=0;q<4;q++)
                {
                    s.Ring(q,4,out float x,out float z);
                    Check(Vector3.Distance(p[i*sides+q*sides/4],new Vector3(x,s.Y,z))<1e-6,"Polygon extremum changed");
                }
                continue;
            }
            Check(Math.Abs(p[i*sides].X-(s.X+s.Width/2))<1e-6f && p[i*sides].Y==s.Y,
                "Mesh misses the exact control station.");
            Check(Math.Abs(p[i*sides+sides/4].Z-(s.Z+s.Height/2))<1e-6f,
                "Ellipse height or offset changed.");
        }
        double volume=0;
        for(int i=0;i<mesh.Triangles.Length;i+=3)
        {
            int a=mesh.Triangles[i],b=mesh.Triangles[i+1],c=mesh.Triangles[i+2];
            var normal=Vector3.Cross(p[b]-p[a],p[c]-p[a]);
            Check(normal.LengthSquared()>1e-10,"Degenerate face.");
            volume+=Vector3.Dot(p[a],Vector3.Cross(p[b],p[c]))/6.0;
            Edge(a,b); Edge(b,c); Edge(c,a);
        }
        Check(volume>0 && edges.Values.All(v=>v.N==2 && v.Balance==0),
            "Loft is not closed and consistently wound.");
        void Edge(int a,int b)
        {
            var key=(Math.Min(a,b),Math.Max(a,b));
            edges.TryGetValue(key,out var n);
            edges[key]=(n.N+1,n.Balance+(a<b?1:-1));
        }
    }

    private static void Check(bool valid,string reason)
    {
        if (!valid) throw new InvalidOperationException(reason);
    }
}
