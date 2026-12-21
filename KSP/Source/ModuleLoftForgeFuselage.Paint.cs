using System;
using System.Globalization;
using UnityEngine;

namespace LoftForge
{
    public sealed partial class ModuleLoftForgeFuselage
    {
        [KSPField(isPersistant=true)] public int surfaceStyle;
        [KSPField(isPersistant=true)] public int hullTint=0xFFFFFF;

        private readonly struct PaintSettings
        {
            internal readonly int Style, RGB;
            internal PaintSettings(int style,int rgb)
            {
                Style=style>=0 && style<=2 ? style : 0;
                RGB=rgb>=0 && rgb<=0xffffff ? rgb : 0xffffff;
            }
            internal Color Tint => new Color32((byte)(RGB>>16),(byte)(RGB>>8),(byte)RGB,255);
        }

        private PaintSettings SavedPaint => new PaintSettings(surfaceStyle,hullTint);
        private PaintSettings draftPaint;
        private bool painting;
        private Material hullMaterial, draftMaterial;
        private string paintHex;
        private static readonly string[] Finishes={"Factory","Clean","Sport"};
        private static readonly int[] Swatches={0xFFFFFF,0xCED7DC,0x8896A5,0x393F48,0xA5AA7A,0x43C9B4,0x5694F6,0xFFE27D,0xFF8840,0xE84F54};

        private Material Paint(ref Material target,PaintSettings paint,Material fallback)
        {
            Material template=Skin(fallback,paint.Style);
            if(target==null) target=new Material(template);
            target.mainTexture=template.mainTexture;
            target.color=paint.Tint;
            return target;
        }

        private void SavePaint(PaintSettings value)
        {
            surfaceStyle=value.Style;
            hullTint=value.RGB;
            if(generated==null) return;
            var renderer=generated.GetComponent<MeshRenderer>();
            renderer.sharedMaterial=Paint(ref hullMaterial,value,renderer.sharedMaterial);
        }

        private void ChangePaint(int style,int rgb,int channel=-1)
        {
            var value=new PaintSettings(style,rgb);
            if(!value.Equals(draftPaint))
            {
                if(channel<0 || typing!=channel)
                {
                    bool dirty=previewDirty;
                    Remember(Capture());
                    previewDirty=dirty;
                }
                typing=channel;
                draftPaint=value;
                editMessage="";
            }
            paintHex=draftPaint.RGB.ToString("X6");
        }

        private void DrawPaint()
        {
            GUILayout.Space(12);
            GUILayout.Label(L("Skin"));
            GUILayout.BeginHorizontal();
            for(int i=0;i<Finishes.Length;i++)
                if(Button(Finishes[i],i!=draftPaint.Style)) ChangePaint(i,draftPaint.RGB);
            GUILayout.EndHorizontal();
            GUILayout.Space(12);
            GUILayout.Label(L("PaintHint"));
            Rect sample=GUILayoutUtility.GetRect(40,42,GUILayout.ExpandWidth(true));
            if(Event.current.type==EventType.Repaint) Box(sample,draftPaint.Tint);
            GUILayout.BeginHorizontal();
            foreach(int rgb in Swatches)
            {
                if(GUILayout.Button("",GUILayout.Height(34))) ChangePaint(draftPaint.Style,rgb);
                if(Event.current.type!=EventType.Repaint) continue;
                var rect=GUILayoutUtility.GetLastRect();
                rect.x+=5; rect.y+=5; rect.width-=10; rect.height-=10;
                Box(rect,new PaintSettings(0,rgb).Tint);
            }
            GUILayout.EndHorizontal();
            for(int i=0;i<3;i++)
            {
                int shift=(2-i)*8;
                int prior=(draftPaint.RGB>>shift)&255;
                GUILayout.BeginHorizontal();
                GUILayout.Label("RGB"[i]+"  "+prior,GUILayout.Width(80));
                GUILayout.Space(4);
                int value=Mathf.RoundToInt(GUILayout.HorizontalSlider(prior,0,255,GUILayout.ExpandWidth(true)));
                if(prior!=value) ChangePaint(draftPaint.Style,(draftPaint.RGB&~(255<<shift))|(value<<shift),10+i);
                GUILayout.EndHorizontal();
            }
            if(Event.current.rawType==EventType.MouseUp && typing>=10) typing=-1;
            GUILayout.BeginHorizontal();
            GUILayout.Label("HEX  #",GUILayout.Width(80));
            paintHex=GUILayout.TextField(paintHex ?? draftPaint.RGB.ToString("X6"),7,GUILayout.Width(123));
            string hex=paintHex.TrimStart('#');
            int color=0;
            bool valid=hex.Length==6 && int.TryParse(hex,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out color);
            if(Button("SetColor",valid)) ChangePaint(draftPaint.Style,color);
            if(Button("ResetColor")) ChangePaint(0,0xffffff);
            GUILayout.EndHorizontal();
            GUILayout.Space(14);
        }
    }
}
