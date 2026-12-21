using System;
using UnityEngine;

namespace LoftForge
{
    public sealed partial class ModuleLoftForgeFuselage
    {
        private static readonly Material[] skins=new Material[5];
        private Material Skin(Material fallback,int style=0)
        {
            int index=style==0 ? (int)Kind : 2+style;
            if(skins[index]!=null) return skins[index];
            var map=GameDatabase.Instance.GetTexture("LoftForge/Textures/LF_"+(style==0?Kind.ToString():Finishes[style]),false);
            var shader=Shader.Find("KSP/Diffuse");
            if(map==null || shader==null)
            {
                Debug.LogWarning("[LoftForge] Missing skin or shader for "+Kind);
                return fallback;
            }
            map.wrapMode=TextureWrapMode.Repeat;
            map.filterMode=FilterMode.Trilinear;
            map.anisoLevel=4;
            return skins[index]=new Material(shader){name="LoftForge "+Kind,mainTexture=map};
        }

        // PartLoader strips the module after building the icon. Keep the
        // thumbnail independent of the live hull and its destruction path.
        public override void OnIconCreate()
        {
            var owner=part ?? GetComponent<Part>();
            var root=owner==null ? null : owner.FindModelTransform("model");
            if(root==null || !enableStationEditing) return;
            var renderers=root.GetComponentsInChildren<MeshRenderer>(true);
            if(renderers.Length==0) return;
            var icon=new GameObject("LoftForge icon"){layer=root.gameObject.layer};
            icon.transform.SetParent(root,false);
            var geometry=BodyGeometry.Build(LoftCurve.Sample(StationLoft.Default()),Kind,.055f);
            var shape=new Mesh{name="LoftForge "+Kind+" icon"};
            FillSurface(shape,geometry);
            icon.AddComponent<MeshFilter>().sharedMesh=shape;
            icon.AddComponent<MeshRenderer>().sharedMaterial=Skin(renderers[0].sharedMaterial);
            foreach(var renderer in renderers) renderer.enabled=false;
        }

        private static Vector3 Position(MeshData mesh,int i) =>
            new Vector3(mesh.Points[3*i],mesh.Points[3*i+1],mesh.Points[3*i+2]);

        // BodyGeometry stores the exterior first and, for shells, the
        // reversed interior second. Split vertices only in the display mesh.
        private static void FillSurface(Mesh target,MeshData data)
        {
            int n=data.Sides, rings=data.Rings, count=n*rings;
            int layers=data.Points.Length==3*(count+2) ? 1 : 2;
            int stride=data.Points.Length/(3*layers);
            bool open=stride==count;
            int skin=6*(count-n), block=skin+(open ? 0 : 6*n);
            int sideCount=(n+1)*rings*layers;
            int faceStride=open ? n : n+1;
            var vertices=new Vector3[sideCount+2*layers*faceStride];
            var uv=new Vector2[vertices.Length];
            var triangles=new int[data.Triangles.Length];
            // Average antipodal axis ends so tilt cannot distort or reverse the UV scale.
            float AxisY(int ring) => .5f*(data.Points[3*ring+1]+data.Points[3*(ring+n/2)+1]);
            float length=AxisY(count-n)-AxisY(0);
            float repeats=Math.Max(1,Mathf.RoundToInt(length/4f));
            for(int k=0;k<layers;k++)
            {
                float low=AxisY(k*stride);
                float height=AxisY(k*stride+count-n)-low;
                for(int r=0;r<rings;r++)
                {
                    int src=k*stride+r*n, dest=(k*rings+r)*(n+1);
                    float v=(AxisY(src)-low)/height;
                    for(int j=0;j<=n;j++)
                    {
                        vertices[dest+j]=Position(data,src+j%n);
                        float u=(float)j/n;
                        uv[dest+j]=k==0 ? new Vector2(.001f+.748f*u,v*repeats)
                                         : new Vector2(.751f+.248f*u,.002f+.496f*v);
                    }
                }
                for(int end=0;end<2;end++)
                {
                    int dest=sideCount+(k*2+end)*faceStride;
                    var center=new Vector2(.875f,.75f);
                    for(int j=0;j<n;j++)
                    {
                        float a=j*(Mathf.PI*2/n);
                        vertices[dest+j]=Position(data,k*stride+end*(count-n)+j);
                        uv[dest+j]=center+new Vector2((end==0?-1:1)*Mathf.Cos(a),2*Mathf.Sin(a))*(open && k==1 ? .094f : .112f);
                    }
                    if(!open)
                    {
                        vertices[dest+n]=Position(data,k*stride+count+end);
                        uv[dest+n]=center;
                    }
                }
            }
            for(int t=0;t<triangles.Length;t+=3)
            {
                bool side=t<skin || (layers==2 && t>=block && t<block+skin);
                bool seam=side && t% (6*n)>=6*(n-1);
                for(int i=t;i<t+3;i++)
                {
                    int index=data.Triangles[i], layer=index/stride, p=index%stride;
                    int j=p%n;
                    if(side)
                        triangles[i]=(layer*rings+p/n)*(n+1)+(seam && j==0 ? n : j);
                    else
                    {
                        int end=p>=count ? p-count : (p<n ? 0 : 1);
                        triangles[i]=sideCount+(layer*2+end)*faceStride+(p>=count ? n : j);
                    }
                }
            }
            target.Clear();
            target.indexFormat=vertices.Length>65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            target.vertices=vertices;
            target.uv=uv;
            target.triangles=triangles;
            target.RecalculateNormals();
            var normals=target.normals;
            for(int i=0;i<sideCount;i+=n+1) normals[i]=normals[i+n]=(normals[i]+normals[i+n]).normalized;
            target.normals=normals;
            target.RecalculateBounds();
        }
    }
}
