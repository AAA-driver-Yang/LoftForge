using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace LoftForge
{
    public sealed partial class ModuleLoftForgeFuselage
    {
        [KSPField] public string bodyType="Closed";
        [KSPField] public float unitsPerCubicMetre=160;
        [KSPField] public float dryTonnesPerCubicMetre=.35f;
        [KSPField(isPersistant=true)] public float wallThickness=.025f;
        [KSPField(isPersistant=true)] public bool useOxidizer;
        private float appliedWall,draftWall;
        private bool appliedOxidizer;
        private double committedVolume;
        private double previewVolume;
        private string wallText;
        private float dryMass,fullCost;

        private BodyKind Kind => bodyType=="Open" ? BodyKind.Open : bodyType=="Tank" ? BodyKind.Tank : BodyKind.Closed;
        private static float ClampWall(IReadOnlyList<LoftStation> rows,float wall) =>
            Mathf.Clamp(float.IsNaN(wall) ? .025f : wall,BodyGeometry.MinWall,BodyGeometry.WallLimit(rows));

        private bool Matches(string code,float wall,bool oxidizer) =>
            hullFilter!=null && mesh!=null && hullFilter.sharedMesh==mesh &&
            appliedProfile==code && stationProfile==code && appliedWall==wall && wallThickness==wall &&
            appliedOxidizer==oxidizer && useOxidizer==oxidizer;

        private void UpdateBody(MeshData geometry)
        {
            committedVolume=BodyGeometry.Volume(geometry);
            UpdateFuelMenu();
            if(ExternalTank!=null)
            {
                dryMass=fullCost=0;
                if(HighLogic.LoadedSceneIsEditor) StartCoroutine(SyncTank());
                return;
            }
            dryMass=Math.Max(.005f,(float)committedVolume*dryTonnesPerCubicMetre);
            SetStockResources();
        }

        private PartModule ExternalTank => Kind==BodyKind.Tank && part!=null && part.Modules.Contains("ModuleFuelTanks")
            ? part.Modules["ModuleFuelTanks"] : null;

        private System.Collections.IEnumerator SyncTank()
        {
            // RF initializes its tank definitions in OnStart. Never refill on launch.
            yield return null;
            var tank=ExternalTank;
            if(tank==null || !HighLogic.LoadedSceneIsEditor) yield break;
            try
            {
                var method=tank.GetType().GetMethod("ChangeTotalVolume",new[]{typeof(double),typeof(bool)});
                if(method==null) throw new MissingMethodException("ModuleFuelTanks.ChangeTotalVolume");
                method.Invoke(tank,new object[]{committedVolume*1000d,false});
                MonoUtilities.RefreshContextWindows(part);
            }
            catch(Exception ex) { Debug.LogError("[LoftForge] External tank volume sync failed: "+ex); }
        }

        private void UpdateFuelMenu()
        {
            var action=Events[nameof(SwitchLoftForgeFuel)];
            action.guiActiveEditor=enableStationEditing && Kind==BodyKind.Tank && ExternalTank==null;
            action.guiName=L("SwitchFuel",L(useOxidizer?"RocketFuel":"JetFuel"));
        }

        [KSPEvent(guiActiveEditor=false,guiActive=false,guiName="#LOC_LoftForge_SwitchFuel")]
        public void SwitchLoftForgeFuel()
        {
            if(!started || !HighLogic.LoadedSceneIsEditor || Kind!=BodyKind.Tank || ExternalTank!=null) return;
            bool mixed=!useOxidizer;
            CollectGroup();
            foreach(var member in group)
                if(!member.started || member.ExternalTank!=null || member.committedVolume<=0) return;
            foreach(var member in group)
            {
                member.appliedOxidizer=member.useOxidizer=mixed;
                member.UpdateFuelMenu();
                member.SetStockResources();
                member.Fields.SetOriginalValue();
            }
            if(EditorLogic.fetch!=null)
            {
                EditorLogic.fetch.SetBackup();
                GameEvents.onEditorShipModified.Fire(EditorLogic.fetch.ship);
            }
        }

        private void SetStockResources()
        {
            fullCost=30+dryMass*1500;
            if(Kind!=BodyKind.Tank) return;
            double volume=committedVolume;
            double capacity=BodyGeometry.Capacity(volume,unitsPerCubicMetre);
            var lf=part.Resources.Get("LiquidFuel");
            var ox=part.Resources.Get("Oxidizer");
            bool mixed=ox!=null && ox.maxAmount>0;
            double total=(lf?.maxAmount??0)+(ox?.maxAmount??0);
            double fill=total>0 ? ((lf?.amount??0)+(ox?.amount??0))/total : 1;
            double Set(string name,PartResource resource,double limit)
            {
                if(limit==0)
                {
                    if(resource!=null) part.RemoveResource(name);
                    return 0;
                }
                double amount=resource?.amount??0;
                if(HighLogic.LoadedSceneIsEditor)
                {
                    double ratio=mixed==useOxidizer && resource!=null && resource.maxAmount>0
                        ? amount/resource.maxAmount : fill;
                    amount=ratio*limit;
                }
                if(resource==null)
                {
                    var node=new ConfigNode("RESOURCE");
                    node.AddValue("name",name);
                    node.AddValue("amount","0");
                    node.AddValue("maxAmount",limit.ToString("R",CultureInfo.InvariantCulture));
                    resource=part.AddResource(node);
                }
                resource.maxAmount=limit;
                resource.amount=Math.Max(0,Math.Min(limit,amount));
                return limit*resource.info.unitCost;
            }
            fullCost+=(float)Set("LiquidFuel",lf,capacity*(useOxidizer ? .45 : 1));
            fullCost+=(float)Set("Oxidizer",ox,capacity*(useOxidizer ? .55 : 0));
            if(HighLogic.LoadedSceneIsEditor)
            {
                part.ResetSimulationResources();
                GameEvents.onPartResourceListChange.Fire(part);
                MonoUtilities.RefreshContextWindows(part);
            }
        }

        public float GetModuleMass(float defaultMass,ModifierStagingSituation situation) => dryMass>0 ? dryMass-defaultMass : 0;
        public ModifierChangeWhen GetModuleMassChangeWhen() => ModifierChangeWhen.FIXED;
        public float GetModuleCost(float defaultCost,ModifierStagingSituation situation) => fullCost>0 ? fullCost-defaultCost : 0;
        public ModifierChangeWhen GetModuleCostChangeWhen() => ModifierChangeWhen.FIXED;

        private void SyncWallText() => wallText=(draftWall*1000).ToString("0.###",CultureInfo.InvariantCulture);

        private void DrawBodyControls()
        {
            GUILayout.BeginHorizontal();
            if(Kind==BodyKind.Tank)
            {
                if(ExternalTank!=null) GUILayout.Label(L("ManagedTank",(previewVolume*1000).ToString("F1")));
                else
                {
                    GUILayout.Label(L(useOxidizer?"RocketFuel":"JetFuel"));
                    double units=BodyGeometry.Capacity(previewVolume,unitsPerCubicMetre);
                    GUILayout.Label(L("FuelCapacity",(units*(useOxidizer ? .45 : 1)).ToString("F1"),
                        (units*(useOxidizer ? .55 : 0)).ToString("F1")));
                }
            }
            else
            {
                GUILayout.Label(L("Wall"),GUILayout.Width(146));
                string text=GUILayout.TextField(wallText,12,GUILayout.Width(110));
                if(text!=wallText)
                {
                    wallText=text;
                    if(!float.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out float mm) ||
                        !(mm>=1 && mm<=500)) editMessage="WallError";
                    else
                    {
                        if(typing!=7) Remember(Capture());
                        typing=7;
                        draftWall=mm/1000;
                        previewDirty=true;
                        editMessage="";
                    }
                }
                float actual=ClampWall(draft,draftWall);
                GUILayout.Label(L(actual<draftWall?"WallLimited":"WallActual",(actual*1000).ToString("0.##"),
                    previewVolume.ToString("F3")));
            }
            GUILayout.EndHorizontal();
        }
    }
}
