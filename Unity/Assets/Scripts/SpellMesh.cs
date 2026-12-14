using UnityEngine;
using System.Collections.Generic;

namespace AsciiHero
{
    // One dynamic world-space batch, drawn into the same HDR/bloom pass as the
    // character glyphs. No particle GameObjects, lights or camera copies.
    internal sealed class SpellMesh
    {
        internal enum Brush { Spark,Flame,Smoke,Strand,Foam,Facet,Leaf,Orb,Stream,Seal,Flare,Rupture,Portal,Glyph,Membrane,Horizon,Combustion,Fissure,InkRed,InkGreen }
        const int Capacity=12288;
        readonly List<Vector3> positions=new List<Vector3>(Capacity);
        readonly List<Vector4> uv=new List<Vector4>(Capacity);
        readonly List<Color> colors=new List<Color>(Capacity);
        readonly List<int> indices=new List<int>(Capacity*2);
        readonly GameObject root;
        readonly Mesh mesh;
        readonly Material mat;
        readonly Texture2D flow,alphabet;
        readonly MeshRenderer renderer;
        bool directScene,preview;
        internal Vector3 right,up,view;

        internal SpellMesh(Shader shader)
        {
            mesh=new Mesh{name="Armour spell surfaces"};
            mesh.MarkDynamic();
            flow=FlowTexture();
            mat=new Material(shader);
            mat.SetTexture("_Flow",flow);
            mat.SetTexture("_SpellInk",Resources.Load<Texture2D>("SpellInk"));
            alphabet=SpellLetters();
            mat.SetTexture("_Letters",alphabet);
            root=new GameObject("Spell effects");
            root.AddComponent<MeshFilter>().sharedMesh=mesh;
            renderer=root.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=mat;
            renderer.receiveShadows=false;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        // Four palettes of eight 5x7 symbols. Leave a pixel around each for
        // filtering, including at atlas boundaries. Rows are written top down.
        static Texture2D SpellLetters()
        {
            byte[] rows={
                4,21,14,31,14,21,4,     // *
                0,10,31,10,31,10,0,    // #
                0,4,4,31,4,4,0,        // +
                14,17,23,21,23,16,14,  // @
                0,17,10,4,10,17,0,     // x
                4,14,21,4,4,4,0,      // ^
                4,4,14,14,4,0,4,       // !
                14,17,17,17,17,17,14,  // O
                0,4,10,17,0,0,0,       // ^
                0,1,2,4,8,16,0,        // /
                0,8,4,2,4,8,0,         // >
                0,17,17,17,10,4,0,     // v
                4,4,4,4,4,0,4,         // !
                0,10,31,10,31,10,0,    // #
                4,21,14,31,14,21,4,    // *
                0,17,17,21,21,10,0,    // w
                0,0,9,22,0,0,0,        // ~
                0,0,31,0,31,0,0,       // =
                0,0,14,17,17,14,0,     // o
                0,4,4,31,4,4,0,        // +
                0,1,2,4,8,16,0,        // /
                4,4,4,4,4,4,4,         // |
                4,21,14,31,14,21,4,    // *
                0,17,10,4,10,17,0,     // x
                14,8,8,8,8,8,14,       // [
                14,2,2,2,2,2,14,       // ]
                0,17,10,4,10,17,0,     // x
                0,4,4,31,4,4,0,        // +
                14,19,21,21,25,17,14,  // 0
                4,12,4,4,4,4,14,       // 1
                14,17,23,21,23,16,14,  // @
                0,10,31,10,31,10,0     // #
            };
            var tex=new Texture2D(56,36,TextureFormat.RGBA32,false,true)
                {name="Spell letters",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
            var pixels=new Color32[56*36];
            for(int i=0;i<32;i++)
                for(int y=0;y<7;y++) for(int x=0;x<5;x++)
                    if((rows[i*7+y] & (16>>x))!=0)
                        pixels[(i/8*9+7-y)*56+i%8*7+x+1]=new Color32(255,255,255,255);
            tex.SetPixels32(pixels);tex.Apply(false,true);return tex;
        }

        // Tileable value noise. Different frequencies in R and G break up
        // the silhouette independently from the opacity of a wisp.
        static Texture2D FlowTexture()
        {
            const int size=128;
            var tex=new Texture2D(size,size,TextureFormat.RGBA32,true,true)
                {name="Spell flow",wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Bilinear};
            var pixels=new Color32[size*size];
            var random=new System.Random(714);
            var field=new float[size*size];
            for(int i=0;i<field.Length;i++) field[i]=(float)random.NextDouble();
            float Sample(int x,int y,int period,int offset)
            {
                int step=size/period,a=x/step,b=y/step;
                int a1=(a+1)%period,b1=(b+1)%period;
                float u=Mathf.SmoothStep(0,1,(x%step)/(float)step);
                float v=Mathf.SmoothStep(0,1,(y%step)/(float)step);
                int o=offset+b*size,t=offset+b1*size;
                return Mathf.Lerp(Mathf.Lerp(field[o+a],field[o+a1],u),Mathf.Lerp(field[t+a],field[t+a1],u),v);
            }
            for(int y=0;y<size;y++) for(int x=0;x<size;x++)
            {
                float r=.56f*Sample(x,y,4,0)+.29f*Sample(x,y,8,7)+.15f*Sample(x,y,32,31);
                float g=.58f*Sample(x,y,8,18)+.3f*Sample(x,y,16,27)+.12f*Sample(x,y,64,61);
                pixels[y*size+x]=new Color(r,g,0,1);
            }
            tex.SetPixels32(pixels);tex.Apply(true,true);return tex;
        }
        internal bool Full => positions.Count>=Capacity;
        internal void Hide()=>renderer.enabled=false;
        internal void Begin(Camera cam,bool direct,bool studio)
        {
            if(root.layer!=(direct?0:GlyphLayer.LAYER)) root.layer=direct?0:GlyphLayer.LAYER;
            if(direct!=directScene)
            {
                directScene=direct;
                if(direct) mat.EnableKeyword("DIRECT_SCENE");else mat.DisableKeyword("DIRECT_SCENE");
            }
            if(studio!=preview)
            {
                preview=studio;
                mat.SetFloat("_StudioPreview",studio?1:0);
            }
            positions.Clear();colors.Clear();uv.Clear();indices.Clear();
            right=cam.transform.right;up=cam.transform.up;view=cam.transform.forward;
        }
        internal void Upload()
        {
            renderer.enabled=positions.Count>0;
            if(!renderer.enabled) return;
            mesh.Clear(true);
            mesh.SetVertices(positions);mesh.SetColors(colors);mesh.SetUVs(0,uv);
            mesh.SetTriangles(indices,0,true);
        }
        internal void Dispose()
        {
            Object.Destroy(root);Object.Destroy(mesh);Object.Destroy(mat);Object.Destroy(flow);Object.Destroy(alphabet);
        }
        void Vertex(Vector3 p,Color c,float u,float v,Brush brush,float phase)
        {
            positions.Add(p);colors.Add(c);uv.Add(new Vector4(u,v,(int)brush,phase));
        }
        internal void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color start,Color end,
            Brush brush,float phase=0,float u=0,float v=1)
        {
            int n=positions.Count;
            if(n+4>Capacity) return;
            Vertex(a,start,u,0,brush,phase);Vertex(b,end,v,0,brush,phase);
            Vertex(c,end,v,1,brush,phase);Vertex(d,start,u,1,brush,phase);
            indices.Add(n);indices.Add(n+1);indices.Add(n+2);
            indices.Add(n);indices.Add(n+2);indices.Add(n+3);
        }
        internal void Tile(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color tint,Brush brush,float phase,float u,float v,float step)
            =>Panel(a,b,c,d,tint,phase,u,v,step,step,brush);
        internal void Panel(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color tint,float phase,float u,float v,
            float du,float dv,Brush brush=Brush.Membrane)
        {
            int n=positions.Count;
            if(n+4>Capacity) return;
            Vertex(a,tint,u-du,v-dv,brush,phase);Vertex(b,tint,u,v-dv,brush,phase);
            Vertex(c,tint,u,v,brush,phase);Vertex(d,tint,u-du,v,brush,phase);
            indices.Add(n);indices.Add(n+1);indices.Add(n+2);
            indices.Add(n);indices.Add(n+2);indices.Add(n+3);
        }
        internal void Sprite(Vector3 p,Color tint,float w,float h,Brush brush=Brush.Spark,float phase=0,float tilt=0)
        {
            if(tint.a<.004f || w<.001f || h<.001f) return;
            // Small motes must carry a complete glyph even when crossing cells.
            if(brush==Brush.Spark && w<=.23f)
            {
                phase=tint.g>tint.r ? 3 : tint.b>tint.g ? 4 : 0;
                brush=Brush.Glyph;
                w=Mathf.Max(.107f,w);
                h=w*1.29f;
            }
            var x=(right*Mathf.Cos(tilt)+up*Mathf.Sin(tilt))*(w*.5f);
            var y=(up*Mathf.Cos(tilt)-right*Mathf.Sin(tilt))*(h*.5f);
            Quad(p-x-y,p+x-y,p+x+y,p-x+y,tint,tint,brush,phase);
        }
        internal void Thread(Vector3 a,Vector3 b,Color start,Color end,float wa,float wb)
        {
            var n=Vector3.Cross(view,b-a).normalized;
            Quad(a-n*wa,b-n*wb,b+n*wb,a+n*wa,start,end,Brush.Strand);
        }
    }
}
