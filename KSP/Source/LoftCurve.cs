using System;
using System.Collections.Generic;

namespace LoftForge
{
    // Quintic Bézier in axial distance. Both endpoint second derivatives
    // vanish. Adjacent Smooth spans share a slope in metres per metre.
    internal static class LoftCurve
    {
        internal const int Steps=12;

        internal static int Divisions(LoftStation row,LoftStation next)
        {
            int count=row.Mode==Transition.Linear ? 1 : Steps;
            float angle=Math.Max(Math.Abs(row.TiltX-next.TiltX),Math.Max(Math.Abs(row.TiltZ-next.TiltZ),Math.Abs(row.Roll-next.Roll)));
            return Math.Max(count,(int)Math.Ceiling(angle/8));
        }

        internal static LoftStation[] Sample(IReadOnlyList<LoftStation> rows)
        {
            int count=1;
            for(int i=0;i<rows.Count-1;i++) count+=Divisions(rows[i],rows[i+1]);
            var result=new LoftStation[count];
            int k=0;
            for(int i=0;i<rows.Count-1;i++)
            {
                result[k++]=rows[i];
                int n=Divisions(rows[i],rows[i+1]);
                for(int j=1;j<n;j++) result[k++]=Between(rows,i,(float)j/n);
            }
            result[k]=rows[rows.Count-1];
            return result;
        }

        private static float Limited(float a,float b)
        {
            if(a*b<=0) return 0;
            // Limit the two inner control pairs to keep all six ordered.
            return Math.Sign(a)*Math.Min(Math.Abs(2*a*b/(a+b)),1.2f*Math.Min(Math.Abs(a),Math.Abs(b)));
        }

        internal static LoftStation Between(IReadOnlyList<LoftStation> rows,int i,float t,bool outline=true)
        {
            LoftStation a=rows[i],b=rows[i+1];
            if(t<=0) return a;
            if(t>=1) return b;
            LoftStation prev=i>0 ? rows[i-1] : a;
            LoftStation next=i+2<rows.Count ? rows[i+2] : b;
            float h=b.Y-a.Y;
            double u=1.0-t;
            double blend=t*t*t*(10.0+t*(-15.0+6.0*t));
            double l=t*u*u*u*(1+3*t), r=u*t*t*t*(1+3*u);
            float Curve(float p,float x,float y,float q)
            {
                float d=y-x;
                if(a.Mode==Transition.Linear) return x+d*t;
                float left=0,right=0;
                if(a.Mode==Transition.Smooth)
                {
                    left=i==0 ? d : h*Limited((x-p)/(a.Y-prev.Y),d/h);
                    right=i+2==rows.Count ? d : h*Limited(d/h,(q-y)/(next.Y-b.Y));
                    if(rows.Count==2) left=right=0;
                }
                else if(a.Mode==Transition.EaseIn) right=d;
                else if(a.Mode==Transition.EaseOut) left=d;
                return (float)(x+d*blend+left*l-right*r);
            }

            var shape=outline && (a.Outline!=null || b.Outline!=null)
                ? SectionOutline.Blend(a,b,(float)(a.Mode==Transition.Linear?t:blend),
                    Math.Max(a.Outline?.Resolution ?? StationLoft.RenderSides,b.Outline?.Resolution ?? StationLoft.RenderSides))
                : null;
            return new LoftStation(a.Y+t*h,
                Curve(prev.Width,a.Width,b.Width,next.Width),
                Curve(prev.Height,a.Height,b.Height,next.Height),
                Curve(prev.X,a.X,b.X,next.X),
                Curve(prev.Z,a.Z,b.Z,next.Z),
                a.Power+(b.Power-a.Power)*(a.Mode==Transition.Linear?t:(float)blend),shape,Transition.Linear,
                Curve(prev.TiltX,a.TiltX,b.TiltX,next.TiltX),
                Curve(prev.TiltZ,a.TiltZ,b.TiltZ,next.TiltZ),
                Curve(prev.Roll,a.Roll,b.Roll,next.Roll));
        }
    }
}
