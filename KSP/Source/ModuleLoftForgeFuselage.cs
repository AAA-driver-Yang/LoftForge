using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

[assembly: KSPAssembly("LoftForge", 0, 9)]

namespace LoftForge
{
    public sealed partial class ModuleLoftForgeFuselage : PartModule, IPartMassModifier, IPartCostModifier
    {
        [KSPField(guiActiveEditor = true, guiName = "#LOC_LoftForge_Profile")]
        public string profile = "";

        [KSPField] public bool enableStationEditing;
        [KSPField] public int vertexBudget=48802;
        [KSPField] public int triangleBudget=97600;
        [KSPField] public int collisionBudget=12;
        private int EditLimit => StationLoft.EditLimit(vertexBudget,triangleBudget);
        [KSPField(isPersistant = true)] public string stationProfile = "";

        private readonly List<MeshCollider> spanColliders = new List<MeshCollider>();
        private readonly List<Mesh> spanMeshes = new List<Mesh>();
        private GameObject generated;
        private Mesh mesh;
        private MeshFilter hullFilter;
        private string appliedProfile;
        private bool refreshPending;
        private bool started;

        public override void OnCopy(PartModule source)
        {
            base.OnCopy(source);
            if(!(source is ModuleLoftForgeFuselage src)) return;
            stationProfile=src.stationProfile;
            wallThickness=src.wallThickness;
            useOxidizer=src.useOxidizer;
            SavePaint(src.SavedPaint);
            if(started && HighLogic.LoadedSceneIsEditor && !Matches(stationProfile,wallThickness,useOxidizer))
                ApplyStations(LoadStations(),false);
        }

        public override void OnLoad(ConfigNode node)
        {
            base.OnLoad(node);
            if(started) SavePaint(SavedPaint);
            if(started && HighLogic.LoadedSceneIsEditor && !Matches(stationProfile,wallThickness,useOxidizer))
                ApplyStations(LoadStations(),false);
        }
        private bool farErrorLogged;

        public override string GetModuleDisplayName() => "LoftForge";

        public override void OnStart(StartState state)
        {
            base.OnStart(state);
            Fields[nameof(profile)].guiName = L("Profile");
            Events[nameof(EditLoftForgeStations)].guiName = L("Edit");
            Events[nameof(EditLoftForgeStations)].guiActiveEditor = enableStationEditing;
            if (HighLogic.LoadedSceneIsEditor || HighLogic.LoadedSceneIsFlight)
            {
                if (enableStationEditing) started=ApplyStations(LoadStations(), false);
            }
        }

        private bool EnsureGeometry()
        {
            if (generated != null)
                return true;
            Transform model = part.FindModelTransform("model");
            if (model == null)
            {
                Debug.LogError("[LoftForge] Missing model root; retaining the stock fallback.");
                return false;
            }

            MeshRenderer[] oldRenderers = model.GetComponentsInChildren<MeshRenderer>(true);
            Material[] oldMaterials = oldRenderers.Length == 0 ? null : oldRenderers[0].sharedMaterials;
            if (oldMaterials == null || oldMaterials.Length == 0 || oldMaterials[0] == null)
            {
                Debug.LogError("[LoftForge] Missing fallback material; retaining the stock fallback.");
                return false;
            }

            MeshFilter[] oldFilters = model.GetComponentsInChildren<MeshFilter>(true);
            Collider[] oldColliders = model.GetComponentsInChildren<Collider>(true);
            generated = new GameObject("LoftForgeHull");
            generated.layer = model.gameObject.layer;
            generated.transform.SetParent(model, false);
            AlignHull(true);
            hullFilter=generated.AddComponent<MeshFilter>();
            // Take the per-instance mesh before any other module reads .mesh.
            // A later getter must not silently detach our writable hull.
            mesh=hullFilter.mesh;
            mesh.name="LoftForge hull";
            generated.AddComponent<MeshRenderer>().sharedMaterial = Paint(ref hullMaterial,SavedPaint,oldMaterials[0]);
            // Remove fallback geometry from both collision and FAR mesh discovery.
            foreach (MeshRenderer renderer in oldRenderers) renderer.enabled = false;
            // FAR 0.17 reads sharedMesh.vertices even for disabled renderers.
            // Remove only the instance components, never the shared stock assets.
            foreach (MeshFilter filter in oldFilters) Destroy(filter);
            foreach (Collider collider in oldColliders)
            {
                collider.enabled = false;
                if (collider is MeshCollider oldHull) oldHull.sharedMesh = null;
            }
            return true;
        }

        private LoftStation[] LoadStations()
        {
            if (StationLoft.TryDecode(stationProfile, out LoftStation[] result)) return result;
            if (!string.IsNullOrEmpty(stationProfile))
                Debug.LogWarning("[LoftForge] Invalid saved profile, using the default shape without overwriting the saved value.");
            return StationLoft.Default();
        }

        private bool ApplyStations(LoftStation[] stations, bool save)
        {
            float wall=ClampWall(stations,wallThickness);
            var samples=LoftCurve.Sample(stations);
            var geometry=BodyGeometry.Build(samples,Kind,wall);
            if (!EnsureGeometry()) return false;
            // An external mesh assignment can still replace the instance.
            // Get a private writable instance without editing another part's asset.
            if(mesh==null || hullFilter.sharedMesh!=mesh)
            {
                var previous=mesh;
                mesh=hullFilter.mesh;
                mesh.name="LoftForge hull";
                if(previous!=null && previous!=mesh) Destroy(previous);
            }
            FillMesh(mesh, geometry, true);
            int[] keys=StationLoft.CollisionKeys(samples,collisionBudget,out float error);
            int sectors=Kind==BodyKind.Open ? BodyGeometry.Sectors : 1;
            int n = (keys.Length-1)*sectors;
            if(error>.05f) Debug.LogWarning("[LoftForge] Simplified collider sample deviation: "+error+" m");
            for (int i = 0; i < n; i++)
            {
                if (i == spanColliders.Count)
                {
                    var go = new GameObject("LoftForgeCollision_" + i);
                    go.layer = generated.layer;
                    go.transform.SetParent(generated.transform, false);
                    var collider = go.AddComponent<MeshCollider>();
                    collider.convex = true;
                    spanColliders.Add(collider);
                    spanMeshes.Add(new Mesh { name = "LoftForge collision span" });
                }
                MeshCollider c = spanColliders[i];
                c.sharedMesh = null;
                int k=i/sectors;
                var collision=sectors==1 ? StationLoft.BuildSpan(samples[keys[k]],samples[keys[k+1]]) :
                    BodyGeometry.WallSector(geometry,keys[k],keys[k+1],i%sectors);
                FillMesh(spanMeshes[i],collision,false);
                c.sharedMesh = spanMeshes[i];
                c.enabled = true;
            }
            for (int i = n; i < spanColliders.Count; i++)
            {
                spanColliders[i].enabled = false;
                spanColliders[i].sharedMesh = null;
            }
            UpdateNodes(stations,new SurfaceGrid(stations,samples,geometry), save && HighLogic.LoadedSceneIsEditor);
            wallThickness=wall;
            appliedWall=wall;
            appliedOxidizer=useOxidizer;
            UpdateBody(geometry);
            appliedProfile=StationLoft.Encode(stations);
            if (save) stationProfile=appliedProfile;
            profile = L("Count", stations.Length);
            Debug.Log("[LoftForge] " + bodyType + " stations=" + stations.Length + " colliders=" + n);
            if (!refreshPending) StartCoroutine(RefreshAfterGeometry());
            return true;
        }

        private static void FillMesh(Mesh target, MeshData data, bool visible)
        {
            if (visible) { FillSurface(target,data); return; }
            var vertices = new Vector3[data.Points.Length/3];
            for(int i=0;i<vertices.Length;i++) vertices[i]=Position(data,i);
            target.Clear();
            target.vertices=vertices;
            target.triangles=data.Triangles;
            target.RecalculateBounds();
        }

        private IEnumerator RefreshAfterGeometry()
        {
            refreshPending = true;
            yield return null;
            refreshPending = false;
            if (part == null)
                yield break;

            if(hullFilter==null || mesh==null) yield break;
            if(hullFilter.sharedMesh!=mesh) hullFilter.sharedMesh=mesh;
            // FAR stays optional. Resolve on the actual module instance, not a hard assembly reference.
            foreach (PartModule module in part.Modules)
            {
                if (module == null || module.GetType().Name != "GeometryPartModule")
                    continue;
                try
                {
                    MethodInfo rebuild = module.GetType().GetMethod("GeometryPartModuleRebuildMeshData",
                        BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
                    if (rebuild == null)
                        throw new MissingMethodException(module.GetType().FullName, "GeometryPartModuleRebuildMeshData");
                    rebuild.Invoke(module, null);
                    Debug.Log("[LoftForge] Requested FAR geometry refresh for " + profile + ".");
                }
                catch (Exception ex)
                {
                    if (!farErrorLogged)
                    {
                        farErrorLogged = true;
                        Debug.LogWarning("[LoftForge] FAR refresh failed: " + (ex.InnerException ?? ex));
                    }
                }
                break;
            }
            if (HighLogic.LoadedSceneIsEditor && EditorLogic.fetch != null && EditorLogic.fetch.ship != null)
                GameEvents.onEditorShipModified.Fire(EditorLogic.fetch.ship);
        }

        public void OnDestroy()
        {
            CloseStationEditor();
            foreach (Mesh span in spanMeshes)
                if (span != null) Destroy(span);
            if (generated != null) Destroy(generated);
            if (mesh != null) Destroy(mesh);
            if(hullMaterial!=null) Destroy(hullMaterial);
        }
    }
}
