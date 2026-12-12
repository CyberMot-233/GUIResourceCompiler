using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace CS2MapCompiler
{
    // Read-only cursor for DMX binary 9. Follow actual element references, never
    // infer worldspawn from a byte pattern (a material or another entity may match).
    // The writer still uses Valve's converter and validates the entire round trip.
    internal sealed class FastMapMetadata
    {
        internal readonly Dictionary<string, string> Values = new Dictionary<string, string>();
        internal string CameraText;
        private static readonly int[] Width = { 0, 4, 4, 4, 1, 4, 0, 4, 4, 8, 12, 16, 12, 16, 64, 8, 1 };
        private const int MaxStrings = 1000000, MaxElements = 4000000, MaxStringBytes = 1024 * 1024;
        private enum ElementKind : byte { Other, Root, World, Properties, Camera }

        private sealed class Cursor
        {
            private readonly Stream stream;
            private readonly CancellationToken token;
            private readonly byte[] data = new byte[65536];
            private int at, end;
            internal Cursor(Stream stream, CancellationToken token) { this.stream = stream; this.token = token; }
            internal long Remaining { get { return stream.Length - stream.Position + end - at; } }
            private void Fill()
            {
                token.ThrowIfCancellationRequested();
                at = 0;
                end = stream.Read(data, 0, data.Length);
                if (end == 0) throw new EndOfStreamException();
            }
            internal int Byte() { if (at == end) Fill(); return data[at++]; }
            internal int Int()
            {
                if (end - at < 4) return Byte() | (Byte() << 8) | (Byte() << 16) | (Byte() << 24);
                int value = data[at] | (data[at + 1] << 8) | (data[at + 2] << 16) | (data[at + 3] << 24);
                at += 4;
                return value;
            }
            internal int Count(int limit = int.MaxValue)
            {
                int count = Int();
                if (count < 0 || count > limit) throw new InvalidDataException("Invalid DMX entry count.");
                return count;
            }
            internal void Skip(long n)
            {
                if (n < 0) throw new InvalidDataException("Invalid DMX length.");
                int buffered = end - at;
                if (n <= buffered) { at += (int)n; return; }
                if (n > Remaining) throw new EndOfStreamException();
                stream.Seek(n - buffered, SeekOrigin.Current);
                at = end = 0;
            }
            internal string CString(bool decode)
            {
                using (var joined = decode ? new MemoryStream() : null)
                {
                    while(true)
                    {
                        if(at==end) Fill();
                        int zero=Array.IndexOf(data,(byte)0,at,end-at), len=(zero<0 ? end : zero)-at;
                        if(decode && joined.Length+len>MaxStringBytes) throw new NotSupportedException("Large DMX dictionary string.");
                        if(zero>=0 && decode && joined.Length==0)
                        { string s=Encoding.UTF8.GetString(data,at,len); at=zero+1; return s; }
                        if(decode) joined.Write(data,at,len);
                        at+=len;
                        if(zero>=0) { at++; return decode ? Encoding.UTF8.GetString(joined.GetBuffer(),0,(int)joined.Length) : null; }
                    }
                }
            }
        }
        internal static FastMapMetadata Read(Stream file, bool wantCamera, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested(); file.Position=0;
            var r=new Cursor(file,cancel);
            if(!r.CString(true).StartsWith("<!-- dmx encoding binary 9 format vmap ",StringComparison.Ordinal))
                throw new NotSupportedException("Not a VMAP in DMX binary 9 encoding.");
            int prefixes=r.Count(1024);
            for(int i=0;i<prefixes;i++)
            {
                int entries=r.Count(100000);
                for(int j=0;j<entries;j++) { r.CString(false); SkipValue(r,r.Byte(),true); }
            }
            int stringCount=r.Count(MaxStrings);
            if(stringCount>r.Remaining) throw new InvalidDataException("Incomplete DMX string table.");
            var dictionary=new string[stringCount]; long chars=0;
            for(int i=0;i<stringCount;i++)
            {
                dictionary[i]=r.CString(true); chars+=dictionary[i].Length;
                if(chars>32L*1024*1024) throw new NotSupportedException("Large DMX dictionary.");
            }
            int count=r.Count(MaxElements);
            if(count==0 || 24L*count>r.Remaining) throw new InvalidDataException("Incomplete DMX element table.");
            // Names/UUIDs need not be materialized. Keep only element type tags.
            var types = new ElementKind[count];
            for(int i=0;i<count;i++)
            {
                string type = StringAt(dictionary, r.Int());
                r.Skip(20);
                switch (type)
                {
                    case "CMapRootElement": types[i] = ElementKind.Root; break;
                    case "CMapWorld": types[i] = ElementKind.World; break;
                    case "EditGameClassProps": types[i] = ElementKind.Properties; break;
                    case "CStoredCamera": types[i] = ElementKind.Camera; break;
                }
            }
            if (types[0] != ElementKind.Root) throw new NotSupportedException("Unrecognized map root.");
            var result=new FastMapMetadata();
            int world=-1, props=-1, camera=-1;
            string pos=null, look=null;
            for(int i=0;i<count;i++)
            {
                if((i&255)==0) cancel.ThrowIfCancellationRequested();
                int entries=r.Count(1000000); bool isWorld=false;
                var names=i==props ? new HashSet<string>(StringComparer.Ordinal) : null;
                for(int j=0;j<entries;j++)
                {
                    int keyIndex=r.Int(), type=r.Byte();
                    if(i!=0 && i!=world && i!=props && i!=camera) { SkipValue(r,type,false); continue; }
                    string key=StringAt(dictionary,keyIndex);
                    if(i==0 && type==1 && key=="world") world=Reference(r,types,ElementKind.World);
                    else if(i==0 && type==1 && key=="defaultcamera")
                    {
                        int id=r.Int();
                        if(id==-2) r.CString(false);
                        camera=id>=0 && id<count && types[id]==ElementKind.Camera ? id : -1;
                    }
                    else if(i==world && type==1 && key=="entity_properties") props=Reference(r,types,ElementKind.Properties);
                    else if(i==props && (key=="classname" || key.StartsWith("steamaudio_",StringComparison.Ordinal)))
                    {
                        if(type!=5 || !names.Add(key)) throw new InvalidDataException("Invalid or duplicate worldspawn string: "+key);
                        string value=StringAt(dictionary,r.Int());
                        if(key=="classname") isWorld=value=="worldspawn"; else result.Values.Add(key,value);
                    }
                    else if(i==camera && type==10 && (key=="position" || key=="lookat"))
                    {
                        string vector=Float(r)+" "+Float(r)+" "+Float(r);
                        if(key=="position") pos=vector; else look=vector;
                    }
                    else SkipValue(r,type,false);
                }
                if(wantCamera && i==0 && camera<0) return result;
                if(wantCamera && i==camera)
                {
                    if(pos!=null && look!=null) result.CameraText="\"defaultcamera\" \"CStoredCamera\" { \"position\" \"vector3\" \""+pos+"\" \"lookat\" \"vector3\" \""+look+"\" }";
                    return result;
                }
                if(!wantCamera && i==props)
                {
                    if(!isWorld) throw new InvalidDataException("The map world references a non-worldspawn entity.");
                    return result; // geometry after this element need not be visited
                }
            }
            throw new NotSupportedException("Unrecognized world/camera reference order.");
        }
        private static int Reference(Cursor r, ElementKind[] types, ElementKind type)
        {
            int id = r.Int();
            if (id < 0 || id >= types.Length || types[id] != type) throw new NotSupportedException("Unrecognized DMX element reference.");
            return id;
        }
        private static string StringAt(string[] strings,int i)
        { if(i<0 || i>=strings.Length) throw new InvalidDataException("Invalid DMX string index."); return strings[i]; }
        private static string Float(Cursor r) { return BitConverter.ToSingle(BitConverter.GetBytes(r.Int()),0).ToString("R",CultureInfo.InvariantCulture); }
        private static void SkipValue(Cursor r,int type,bool prefix)
        {
            bool array=type>=32;
            if(array) type-=32;
            if(type<=0 || type>=Width.Length) throw new NotSupportedException("Unknown DMX attribute type: "+type);
            int count=array ? r.Count() : 1;
            if(type==5 && (array || prefix)) { for(int i=0;i<count;i++) r.CString(false); }
            else if(type==6) { for(int i=0;i<count;i++) r.Skip(r.Count()); }
            else if(type==1) { for(int i=0;i<count;i++) if(r.Int()==-2) r.CString(false); }
            else r.Skip((long)count*Width[type]);
        }
    }
}
