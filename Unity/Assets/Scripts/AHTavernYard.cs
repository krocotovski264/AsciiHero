using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace AsciiHero
{
    public partial class StoryLocation
    {
        readonly List<TavernYard> tavernYards = new List<TavernYard>();
        public Action<string, float, Vector3> yardSound;

        void BuildTavernYard(Mats mats, Vector2 doorway, float yaw)
        {
            var yard = new GameObject("Tavern courtyard").transform;
            yard.SetParent(root.transform, false);
            yard.localPosition = L3(doorway);
            yard.localRotation = Quaternion.Euler(0,yaw,0);
            tavernYards.Add(new TavernYard(yard,mats,colliders));
        }

        bool InTavernYard(Vector3 local)
        {
            foreach (var yard in tavernYards)
                if (yard.Contains(local)) return true;
            return false;
        }
    }

    sealed class TavernYard
    {
        // The fixed gameplay camera looks along -Z, so negative local X appears on screen right.
        const float outerFence = -24f, wallFence = -5.5f, rearFence = -17.5f;
        static readonly Rect footprint = Rect.MinMaxRect(outerFence-.08f,rearFence-.1f,wallFence+.08f,0f);
        static readonly Rect range = Rect.MinMaxRect(-21.4f,-12.1f,-10.2f,-4.8f);

        internal static float LevelGroundDistance(float x, float z)
        {
            float Distance(float minX, float maxX, float minZ, float maxZ)
            {
                float dx = Mathf.Max(0,Mathf.Max(minX-x,x-maxX));
                float dz = Mathf.Max(0,Mathf.Max(minZ-z,z-maxZ));
                return Mathf.Sqrt(dx*dx+dz*dz);
            }
            float house = Distance(-6.9f,6.9f,-12.3f,0);
            float porch = Distance(-2f,2f,-.5f,2.5f);
            float yard = Distance(footprint.xMin,footprint.xMax,footprint.yMin,footprint.yMax);
            return Mathf.Min(house,Mathf.Min(porch,yard));
        }
        readonly Transform root;
        readonly List<Fowl> birds = new List<Fowl>();
        readonly System.Random random = new System.Random(19327);
        AnimalModel dog;
        float lastT = -1, dogLookAt = 9;
        float Rand(float a, float b) => Mathf.Lerp(a,b,(float)random.NextDouble());

        sealed class Fowl
        {
            public AnimalModel rig;
            public Vector2 p, target;
            public float pace, phase, wait, voice;
            public bool duck;
        }

        public bool Contains(Vector3 local)
        {
            var p = Quaternion.Inverse(root.localRotation)*(local-root.localPosition);
            return footprint.Contains(new Vector2(p.x,p.z));
        }

        public TavernYard(Transform root, Mats mats, List<Collider2> colliders)
        {
            this.root = root;
            Vector3 Loc(Vector2 p) => root.localPosition+root.localRotation*new Vector3(p.x,0,p.y);
            void Block(Vector2 a, Vector2 b, float thickness)
            {
                var p = Loc(a); var q = Loc(b);
                colliders.Add(Collider2.Box(Mathf.Min(p.x,q.x)-thickness,Mathf.Max(p.x,q.x)+thickness,
                    Mathf.Min(p.z,q.z)-thickness,Mathf.Max(p.z,q.z)+thickness));
            }
            void Fence(Vector2 a, Vector2 b)
            {
                var d = b-a;
                int panels = Mathf.CeilToInt(d.magnitude/2.06f);
                float yaw = Mathf.Atan2(-d.y,d.x)*Mathf.Rad2Deg;
                for (int i = 0; i < panels; i++)
                {
                    var p = Vector2.Lerp(a,b,(i+.5f)/panels);
                    var section = NatureLib.Place("fence",mats,root,new Vector3(p.x,0,p.y),yaw,1);
                    section.transform.localScale = new Vector3(d.magnitude/(panels*2.06f),1,1);
                }
                Block(a,b,.055f);
            }
            void Prop(string name, float x, float z, float scale, float yaw = 0)
            {
                NatureLib.Place(name,mats,root,new Vector3(x,0,z),yaw,scale);
            }

            var frontCorner = new Vector2(outerFence,0);
            var backCorner = new Vector2(outerFence,rearFence);
            Fence(frontCorner,new Vector2(wallFence,0));
            Fence(frontCorner,backCorner);
            Fence(backCorner,new Vector2(wallFence,rearFence));
            // The back return meets the side of the inn.
            Fence(new Vector2(wallFence,rearFence),new Vector2(wallFence,-10.1f));

            var ground = new Mesh { name = "Courtyard foundation" };
            ground.vertices = new[]
            {
                new Vector3(footprint.xMin,-.012f,footprint.yMin), new Vector3(footprint.xMin,-.012f,footprint.yMax),
                new Vector3(footprint.xMax,-.012f,footprint.yMax), new Vector3(footprint.xMax,-.012f,footprint.yMin)
            };
            ground.triangles = new[] {0,1,2,0,2,3};
            ground.RecalculateNormals();
            ground.RecalculateBounds();
            MeshGen.AddGlyphUV(ground,false);
            MeshGen.Obj(ground,mats["GROUND"],root,Vector3.zero,Quaternion.identity,false,"Courtyard foundation");

            var path = new[] { new Vector2(0,-.35f), new Vector2(0,1.4f), new Vector2(.12f,2.3f) };
            Forest.PathStrip(root,mats["ROAD"],path,1.07f,.012f,"Tavern threshold",mats["GROUND"]);
            var yardPath = new[] { new Vector2(-6.2f,-1.15f),new Vector2(-10.8f,-1.65f),
                new Vector2(-15.4f,-2.95f), new Vector2(-20.2f,-2.7f) };
            Forest.PathStrip(root,mats["ROAD"],yardPath,.69f,.006f,"Yard path",mats["GROUND"]);
            Prop("bench",-12.3f,-1.1f,.95f,-5);
            Prop("well",-17.4f,-3.45f,.87f,32);
            Prop("crate",-6.9f,-4.9f,.88f,-21);
            Prop("crate",-7.2f,-5.9f,.67f,-45);
            Prop("hay",-7.3f,-8.1f,.82f,-22);
            Prop("cart",-8.15f,-12.35f,.92f,-25);
            Prop("log",-7.35f,-10.2f,.66f,93);
            Prop("log",-6.75f,-9.9f,.54f,82);
            Prop("barrel",-21.5f,-1.55f,.75f,-5);
            Prop("bags",-22.25f,-1.4f,.75f);
            Prop("fern3",-23.3f,-1.52f,.82f,67);
            Prop("bush2",-22.7f,-15.9f,1.14f);
            Prop("fern1",-6.8f,-3.7f,.72f);

            var pool = new Vector2(-17.7f,-14.2f);
            var ellipse = MeshGen.Cylinder(1.31f,1.31f,.025f,32);
            MeshGen.AddGlyphUV(ellipse,false);
            var water = mats.Tint("STEEL",0x366d7b);
            var pond = MeshGen.Obj(ellipse,water,root,new Vector3(pool.x,.015f,pool.y),Quaternion.identity,false,"Courtyard pool");
            pond.transform.localScale = new Vector3(1.28f,1,1);
            for (int i = 0; i < 17; i++)
            {
                float angle = i*2*Mathf.PI/17;
                Prop(i%2 == 0 ? "rock1" : "rock3",pool.x+1.53f*Mathf.Cos(angle),
                    pool.y+1.30f*Mathf.Sin(angle),Rand(.46f,.64f),Rand(0,360));
            }

            var grass = new List<Vector3>();
            var seeds = new List<float>();
            for (int i = 0; i < 800; i++)
            {
                float x = Rand(outerFence+.16f,wallFence-.47f);
                float z = Rand(rearFence+.16f,-.16f);
                var p = new Vector2(x,z);
                bool border = x < outerFence+1.15f || z > -.75f || z < rearFence+1.25f;
                if (!border && (z > -2 || Rand(0,1) > .45f)) continue;
                if ((p-pool).sqrMagnitude < 2.1f*2.1f || (p-new Vector2(-8.7f,-2.65f)).sqrMagnitude < 2 ||
                    (p-new Vector2(-17.4f,-3.45f)).sqrMagnitude < 1.7f) continue;
                grass.Add(new Vector3(x,-.008f,z));
                seeds.Add(Rand(0,1));
            }
            GlyphLayer.MakeGrass(grass,seeds,root,new Color(.16f,.42f,.24f),new Color(.38f,.62f,.29f),.86f);

            var kennel = new GameObject("Dog shelter").transform;
            kennel.SetParent(root,false);
            kennel.localPosition = new Vector3(-8.7f,0,-2.65f);
            AnimalModel.Place("kennel",mats,kennel,Vector3.zero);
            dog = AnimalModel.Place("dog",mats,kennel,new Vector3(0,.025f,.25f));
            // The entrance faces the road so the dog's head is visible.

            for (int i = 0; i < 7; i++)
            {
                bool duck = i >= 4;
                var p = new Vector2(-11.5f-(i%3)*3.2f,-5.3f-i*.90f);
                var bird = AnimalModel.Place(duck ? "duck" : "hen",mats,root,new Vector3(p.x,0,p.y));
                if (bird == null) continue;
                birds.Add(new Fowl { rig=bird,p=p,target=BirdTarget(),duck=duck,
                    pace=Rand(.43f,.72f),phase=Rand(0,6),voice=Rand(4,20) });
            }
        }

        Vector2 BirdTarget() => new Vector2(Rand(range.xMin,range.xMax),Rand(range.yMin,range.yMax));

        public void Update(float t, Vector3 focus, Action<string,float,Vector3> play)
        {
            float dt = lastT < 0 ? 0 : Mathf.Clamp(t-lastT,0,.055f);
            lastT = t;
            if (dt <= 0 || (root.localPosition-focus).sqrMagnitude > 26f*26f) return;
            foreach (var b in birds)
            {
                if (b.wait > 0)
                {
                    b.wait -= dt;
                    if (b.wait <= 0) b.target = BirdTarget();
                    if (b.rig.head != null) b.rig.head.localRotation = Quaternion.Euler(9*Mathf.Sin(t*5+b.phase),0,0);
                }
                else
                {
                    var to = b.target-b.p;
                    if (to.sqrMagnitude < .033f) b.wait = Rand(.55f,2.15f);
                    else
                    {
                        var dir = to.normalized;
                        var aim = Quaternion.LookRotation(new Vector3(dir.x,0,dir.y));
                        b.rig.root.localRotation = Quaternion.RotateTowards(b.rig.root.localRotation,aim,230*dt);
                        b.p = Vector2.MoveTowards(b.p,b.target,b.pace*dt);
                        b.phase += dt*(b.duck ? 10f : 17f);
                    }
                }
                float stride = b.wait > 0 ? 0 : Mathf.Sin(b.phase);
                b.rig.root.localPosition = new Vector3(b.p.x,Mathf.Abs(stride)*.018f,b.p.y);
                b.rig.left.localRotation = Quaternion.Euler(21*stride,0,0);
                b.rig.right.localRotation = Quaternion.Euler(-21*stride,0,0);
                if (b.wait <= 0) b.rig.head.localRotation = Quaternion.Euler(5*stride,0,3*stride);
                b.voice -= dt;
                if (b.voice <= 0)
                {
                    b.voice = Rand(13,34);
                    play?.Invoke(b.duck ? "yard_duck" : "yard_hen",.55f,b.rig.root.position);
                }
            }

            if (dog == null) return;
            dogLookAt -= dt;
            if (dogLookAt < -3.5f) dogLookAt = Rand(17,32);
            float look = Mathf.Clamp01(-dogLookAt/3.5f);
            float up = Mathf.SmoothStep(0,1,Mathf.Clamp01(look*5f))
                       * (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.75f,1,look)));
            dog.head.localRotation = Quaternion.Euler(7-26*up,Mathf.Sin(look*8)*25*up,2*Mathf.Sin(t*2));
        }
    }

    sealed class AnimalModel
    {
        sealed class Asset
        {
            public Mesh mesh;
            public Material material;
            public Vector3[] pivots;
        }
        static readonly Dictionary<string,Asset> assets = new Dictionary<string,Asset>();
        public Transform root, head, left, right;

        public static AnimalModel Place(string name, Mats mats, Transform parent, Vector3 position)
        {
            if (!assets.TryGetValue(name,out var a))
            {
                var file = Resources.Load<TextAsset>("Yard/"+name);
                if (file == null) return null;
                a = Read(file,mats);
                assets.Add(name,a);
            }
            var obj = new GameObject(name);
            var result = new AnimalModel { root=obj.transform };
            result.root.SetParent(parent,false);
            result.root.localPosition = position;
            if (a.pivots.Length == 0)
            {
                MeshGen.Obj(a.mesh,a.material,result.root,Vector3.zero,Quaternion.identity);
                return result;
            }
            var bones = new Transform[a.pivots.Length+1];
            bones[0] = result.root;
            for (int i = 0; i < a.pivots.Length; i++)
            {
                bones[i+1] = new GameObject("Joint "+i).transform;
                bones[i+1].SetParent(result.root,false);
                bones[i+1].localPosition = a.pivots[i];
            }
            result.head = bones[1]; result.left = bones[2]; result.right = bones[3];
            var skin = obj.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh = a.mesh; skin.sharedMaterial = a.material;
            skin.bones = bones; skin.rootBone = result.root;
            skin.localBounds = new Bounds(a.mesh.bounds.center,a.mesh.bounds.size+Vector3.one*.3f);
            return result;
        }

        static Asset Read(TextAsset file, Mats mats)
        {
            using (var r = new BinaryReader(new MemoryStream(file.bytes)))
            {
                var a = new Asset { material=new Material(mats["PLATE"]) };
                a.material.color = Color.white;
                a.material.SetFloat("_GearMaps",0);
                a.material.SetFloat("_Metallic",0);
                a.material.SetFloat("_Glossiness",.2f);
                var texture = new Texture2D(2,2,TextureFormat.RGB24,true);
                texture.LoadImage(r.ReadBytes(r.ReadInt32()),true);
                a.material.mainTexture = texture;
                a.pivots = new Vector3[r.ReadByte()];
                for (int i = 0; i < a.pivots.Length; i++) a.pivots[i] = Point(r);
                int count = r.ReadUInt16(), indexCount = r.ReadUInt16();
                var vertices = new Vector3[count];
                var normals = new Vector3[count];
                var uv = new Vector2[count];
                var weights = new BoneWeight[count];
                var indices = new int[indexCount];
                for (int i = 0; i < count; i++)
                {
                    vertices[i] = Point(r); normals[i] = Point(r);
                    uv[i] = new Vector2(r.ReadSingle(),r.ReadSingle());
                    int bone = r.ReadByte();
                    float w = r.ReadByte()/255f;
                    weights[i] = w > .5f
                        ? new BoneWeight {boneIndex0=bone,weight0=w,boneIndex1=0,weight1=1-w}
                        : new BoneWeight {boneIndex0=0,weight0=1-w,boneIndex1=bone,weight1=w};
                }
                for (int i = 0; i < indexCount; i++) indices[i] = r.ReadUInt16();
                a.mesh = new Mesh { name=file.name,vertices=vertices,normals=normals,uv=uv,triangles=indices };
                if (a.pivots.Length > 0)
                {
                    var bind = new Matrix4x4[a.pivots.Length+1];
                    bind[0] = Matrix4x4.identity;
                    for (int i = 0; i < a.pivots.Length; i++) bind[i+1] = Matrix4x4.Translate(-a.pivots[i]);
                    a.mesh.bindposes = bind; a.mesh.boneWeights = weights;
                }
                a.mesh.RecalculateBounds();
                a.mesh.RecalculateTangents();
                MeshGen.AddGlyphUV(a.mesh,false);
                return a;
            }
        }
        static Vector3 Point(BinaryReader r) => new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
    }
}
