#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace LoftForge
{
    // Geometry only. No Unity objects, file access or part mutation.
    public static class LoftForgeApi
    {
        public const string Version="loftforge/1";
        private static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
        private static string F(float n)=>n.ToString("R",Inv);

        public static bool TryCompile(string json,out string profile,out string error)
        {
            profile="";
            if(!Read(json,out var rows,out error)) return false;
            profile=StationLoft.Encode(rows);
            return true;
        }

        public static bool TryExport(string profile,out string json)
        {
            json="";
            if(string.IsNullOrEmpty(profile)||profile.Length>262144 ||
                !StationLoft.TryDecode(profile,out var rows)||StationLoft.Folded(rows)) return false;
            json=Write(rows);
            return true;
        }

        internal static string Write(IReadOnlyList<LoftStation> rows)
        {
            var b=new StringBuilder("{\"format\":\""+Version+"\",\"stations\":[");
            foreach(var s in rows)
            {
                if(b[b.Length-1]!='[') b.Append(',');
                b.Append("\n{\"y\":"+F(s.Y)+",\"width\":"+F(s.Width)+",\"height\":"+F(s.Height)+
                    ",\"x\":"+F(s.X)+",\"z\":"+F(s.Z)+",\"power\":"+F(s.Power)+
                    ",\"tiltX\":"+F(s.TiltX)+",\"tiltZ\":"+F(s.TiltZ)+",\"roll\":"+F(s.Roll)+
                    ",\"transition\":\""+s.Mode+"\"");
                if(s.Outline!=null) b.Append(",\"outline\":\""+s.Outline.Encode()+"\"");
                b.Append('}');
            }
            return b.Append("\n]}").ToString();
        }

        internal static bool Read(string json,out LoftStation[] rows,out string error)
        {
            rows=Array.Empty<LoftStation>();
            error="Size";
            if(string.IsNullOrEmpty(json)||json.Length>262144) return false;
            try
            {
                var result=new Reader(json).Parse();
                error=StationLoft.Validate(result);
                if(error.Length==0 && StationLoft.Folded(result)) error="Fold";
                if(error.Length!=0) return false;
                rows=result;
                return true;
            }
            catch(FormatException e){error=e.Message;return false;}
        }

        // Fixed grammar with ASCII identifiers. Reject duplicate keys, extra
        // properties, non-JSON numbers and trailing tokens on every runtime.
        private sealed class Reader
        {
            private readonly string text;
            private int pos;
            internal Reader(string json){text=json;}
            private static readonly Regex Number=new Regex(@"\G-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?(?:[Ee][+-]?[0-9]+)?");
            private FormatException Fail(string code)=>new FormatException(code+" @"+pos);
            private void Skip(){while(pos<text.Length && " \n\r\t".IndexOf(text[pos])>=0) pos++;}
            private bool Eat(char c)
            {
                Skip();
                if(pos==text.Length || text[pos]!=c)return false;
                pos++;return true;
            }
            private void Need(char c){if(!Eat(c))throw Fail("JSON");}
            private string Str()
            {
                Need('"');
                int start=pos;
                while(pos<text.Length && text[pos]!='"')
                {
                    if(text[pos]<' ' || text[pos]>'~' || text[pos]=='\\'||pos-start>=4096)throw Fail("String");
                    pos++;
                }
                var value=text.Substring(start,pos-start);
                Need('"');return value;
            }
            private float Num()
            {
                Skip();
                var m=Number.Match(text,pos);
                if(!m.Success || m.Length>48 || !float.TryParse(m.Value,NumberStyles.Float,Inv,out var n)
                    ||float.IsInfinity(n)) throw Fail("Number");
                pos+=m.Length;return n;
            }
            private IEnumerable<string> Keys()
            {
                Need('{');
                var used=new HashSet<string>();
                do
                {
                    var key=Str();
                    if(!used.Add(key))throw Fail("Duplicate");
                    Need(':');yield return key;
                }while(Eat(','));
                Need('}');
            }
            internal LoftStation[] Parse()
            {
                var rows=new List<LoftStation>();
                bool version=false;
                foreach(var key in Keys())
                {
                    if(key=="format"){version=Str()==Version;continue;}
                    if(key!="stations")throw Fail("UnknownKey");
                    Need('[');
                    do
                    {
                        if(rows.Count>=StationLoft.MaxStations)throw Fail("CountError");
                        rows.Add(Row());
                    }while(Eat(','));
                    Need(']');
                }
                Skip();
                if(pos!=text.Length)throw Fail("Trailing");
                if(!version)throw Fail("Version");
                return rows.ToArray();
            }

            private LoftStation Row()
            {
                float? y=null,w=null,h=null;
                float x=0,z=0,p=2,tx=0,tz=0,r=0;
                Transition mode=Transition.Linear;
                SectionOutline? outline=null;
                foreach(var key in Keys())
                {
                    switch(key)
                    {
                        case "y":y=Num();break;
                        case "width":w=Num();break;
                        case "height":h=Num();break;
                        case "x":x=Num();break;
                        case "z":z=Num();break;
                        case "power":p=Num();break;
                        case "tiltX":tx=Num();break;
                        case "tiltZ":tz=Num();break;
                        case "roll":r=Num();break;
                        case "transition":
                            var name=Str();
                            if(!Enum.IsDefined(typeof(Transition),name))throw Fail("Transition");
                            mode=(Transition)Enum.Parse(typeof(Transition),name);
                            break;
                        case "outline":
                            if(!SectionOutline.TryRead((",,,,,,"+Str()).Split(','),out outline,true,true))
                                throw Fail("Outline");
                            break;
                        default:throw Fail("UnknownKey");
                    }
                }
                if(!y.HasValue||!w.HasValue||!h.HasValue)throw Fail("Required");
                return new LoftStation(y.Value,w.Value,h.Value,x,z,p,outline,mode,tx,tz,r);
            }
        }
    }
}
