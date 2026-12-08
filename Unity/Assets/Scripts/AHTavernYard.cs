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

        internal void VisitYardAnimals(Action<Vector3> visit)
        {
            foreach (var yard in tavernYards) yard.VisitAnimals(visit);
            foreach (var bird in campaignAnimals) visit(bird.rig.root.position);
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
        const float leftFence = -7.5f, rightFence = 16f, rearFence = -16f;
        static readonly Rect footprint = Rect.MinMaxRect(leftFence-.08f,rearFence-.1f,rightFence+.08f,0f);
        static readonly Rect range = Rect.MinMaxRect(9.1f,-10.3f,14.4f,-4.35f);

        internal static Vector2 AlignDoorToEdge(Vector2 door, Vector2 outward,
            List<KeyValuePair<Vector2,Vector2>> edges, float tile)
        {
            // Positive yard X points left when viewed from the meadow.
            var left = new Vector2(outward.y,-outward.x);
            float limit = Vector2.Dot(door,left);
            foreach (var edge in edges)
            {
                if (Mathf.Abs(Vector2.Dot(edge.Key-door,outward)) > .01f) continue;
                limit = Mathf.Max(limit,Vector2.Dot(edge.Key,left)+tile*.5f);
            }

            var aligned = door+left*(limit-Vector2.Dot(door,left)-footprint.xMax);
            foreach (var edge in edges)
                if (Mathf.Abs(Vector2.Dot(edge.Key-aligned,outward)) < .01f &&
                    Mathf.Abs(Vector2.Dot(edge.Key-aligned,left)) < tile*.5f)
                    return aligned;
            return door;
        }

        internal static float LevelGroundDistance(float x, float z)
        {
            var offset = new Vector2(Mathf.Max(0,Mathf.Max(footprint.xMin-x,x-footprint.xMax)),
                Mathf.Max(0,Mathf.Max(footprint.yMin-z,z-2.5f)));
            return offset.magnitude;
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

            Fence(new Vector2(leftFence,rearFence),new Vector2(leftFence,0));
            Fence(new Vector2(rightFence,rearFence),new Vector2(rightFence,0));
            Fence(new Vector2(leftFence,rearFence),new Vector2(rightFence,rearFence));
            Fence(new Vector2(leftFence,0),new Vector2(-1.55f,0));
            Fence(new Vector2(1.55f,0),new Vector2(rightFence,0));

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
            var yardPath = new[] { new Vector2(1.3f,-.98f),new Vector2(6.3f,-1.3f),
                new Vector2(9.9f,-2.95f),new Vector2(12.2f,-2.65f) };
            Forest.PathStrip(root,mats["ROAD"],yardPath,.69f,.006f,"Yard path",mats["GROUND"]);
            Prop("bench",11.8f,-1.23f,.95f,5);
            Prop("well",13.1f,-3.25f,.87f,-32);
            Prop("crate",6.8f,-4.7f,.88f,21);
            Prop("crate",6.95f,-5.7f,.67f,45);
            Prop("hay",6.75f,-7.55f,.82f,22);
            Prop("cart",8f,-11.85f,.92f,25);
            Prop("log",6.1f,-9.2f,.58f,93);
            Prop("log",6.6f,-9.25f,.49f,82);
            Prop("barrel",13.65f,-1.5f,.55f,5);
            Prop("fern3",15.5f,-1.52f,.82f,67);
            Prop("barrel",-6.6f,-1.45f,.85f);
            Prop("barrel",-6.7f,-2.3f,1);
            Prop("bags",-6.6f,-3.1f,.85f);
            Prop("bush1",-7.1f,-14.8f,1.15f);
            Prop("bush2",15.0f,-14.8f,1.14f);
            Prop("bush1",-7.2f,-4f,.92f);
            Prop("fern1",6.8f,-3.7f,.72f);

            var pool = new Vector2(12.1f,-12.65f);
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
            for (int i = 0; i < 520; i++)
            {
                float x = Rand(6.25f,rightFence-.16f);
                float z = Rand(rearFence+.16f,-.16f);
                var p = new Vector2(x,z);
                bool border = x > rightFence-1.15f || z > -.75f || z < rearFence+1.25f;
                if (!border && (z > -2 || Rand(0,1) > .45f)) continue;
                if ((p-pool).sqrMagnitude < 2.1f*2.1f || (p-new Vector2(8,-2.7f)).sqrMagnitude < 2 ||
                    (p-new Vector2(13.1f,-3.25f)).sqrMagnitude < 1.7f) continue;
                grass.Add(new Vector3(x,-.008f,z));
                seeds.Add(Rand(0,1));
            }
            GlyphLayer.MakeGrass(grass,seeds,root,new Color(.16f,.42f,.24f),new Color(.38f,.62f,.29f),.86f);

            var kennel = new GameObject("Dog shelter").transform;
            kennel.SetParent(root,false);
            kennel.localPosition = new Vector3(8f,0,-2.75f);
            AnimalModel.Place("kennel",mats,kennel,Vector3.zero);
            dog = AnimalModel.Place("dog",mats,kennel,new Vector3(0,.025f,.25f));
            // The entrance faces the road so the dog's head is visible.

            for (int i = 0; i < 7; i++)
            {
                bool duck = i >= 4;
                var p = new Vector2(9.55f+(i%3)*1.35f,-4.8f-i*.81f);
                var bird = AnimalModel.Place(duck ? "duck" : "hen",mats,root,new Vector3(p.x,0,p.y));
                if (bird == null) continue;
                birds.Add(new Fowl { rig=bird,p=p,target=BirdTarget(),duck=duck,
                    pace=Rand(.43f,.72f),phase=Rand(0,6),voice=Rand(4,20) });
            }
        }

        internal void VisitAnimals(Action<Vector3> visit)
        {
            if (dog != null) visit(dog.root.position);
            foreach (var bird in birds) visit(bird.rig.root.position);
        }

        Vector2 BirdTarget() => new Vector2(Rand(range.xMin,range.xMax),Rand(range.yMin,range.yMax));

        public void Update(float t, Vector3 focus, Action<string,float,Vector3> play)
        {
            float dt = lastT < 0 ? 0 : Mathf.Clamp(t-lastT,0,.055f);
            lastT = t;
            var yardFocus = Quaternion.Inverse(root.localRotation)*(focus-root.localPosition);
            var nearest = new Vector2(Mathf.Clamp(yardFocus.x,footprint.xMin,footprint.xMax),
                Mathf.Clamp(yardFocus.z,footprint.yMin,footprint.yMax));
            if (dt <= 0 || (nearest-new Vector2(yardFocus.x,yardFocus.z)).sqrMagnitude > 26f*26f) return;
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
        Transform[] campaignJoints;
        HorseRig horseRig;
        Vector3 campaignBase;
        float modelHeight;

        public static AnimalModel PlaceCampaign(string name, Mats mats, Transform parent, Vector3 position, bool bird, bool whiteHorse = false)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = position;
            var horse = name == "riding-horse" ? HorseRig.Attach(obj.transform,mats,whiteHorse) : null;
            if (horse != null) return new AnimalModel { root=obj.transform,horseRig=horse };
            var a = CampaignModels.Load(name, mats, bird ? CampaignModels.Form.Bird : CampaignModels.Form.Animal);
            if (a == null) { UnityEngine.Object.Destroy(obj); return null; }
            var bones = CampaignModels.Attach(a, obj.transform);
            return new AnimalModel { root = obj.transform, campaignJoints = bones,
                campaignBase = bones[0].localPosition, modelHeight = a.height };
        }

        // Walk, Gallop, Idle, Idle_2 and Eating by Quaternius, CC0 1.0.
        // https://quaternius.com/packs/ultimateanimatedanimals.html
        static readonly Dictionary<string,byte[]> donorMotion = new Dictionary<string,byte[]>();
        internal Vector3 CampaignRidePoint(Vector3 neutral)
        {
            if (horseRig != null) return horseRig.RidePoint(neutral);
            if (campaignJoints == null) return root.TransformPoint(neutral);
            return campaignJoints[0].TransformPoint(neutral-campaignBase);
        }

        const int MotionFrames = 48, MotionChannels = 16, MotionHeader = 7;
        float motionBlend, readyPose;
        internal float CampaignBodyLift { get; private set; }

        static byte[] DonorMotion(string species)
        {
            if (!donorMotion.TryGetValue(species, out var clips))
            {
                var asset = Resources.Load<TextAsset>("AnimalMotion/" + species);
                clips = asset != null ? asset.bytes : null;
                if (clips != null && clips.Length != MotionHeader + 5 * (4 + MotionFrames * MotionChannels))
                    clips = null;
                donorMotion.Add(species, clips);
            }
            return clips;
        }

        static float MotionValue(byte[] clips, int clip, float cycle, int channel)
        {
            int offset = MotionHeader + clip * (4 + MotionFrames * MotionChannels) + 4;
            float frame = Mathf.Repeat(cycle, 1f) * MotionFrames;
            int first = Mathf.FloorToInt(frame);
            int next = (first+1) % MotionFrames;
            return Mathf.Lerp(unchecked((sbyte)clips[offset + first*MotionChannels + channel]),
                unchecked((sbyte)clips[offset + next*MotionChannels + channel]), frame-first);
        }

        public void AnimateCampaign(string name, ref float phase, float t, float speed, float dt, bool ridden = false, float turn = 0, int pivot = 0)
        {
            if (horseRig != null)
            {
                horseRig.Apply(speed,turn,dt,ridden,pivot);
                phase = horseRig.Phase;
                return;
            }
            if (campaignJoints == null) return;
            var b = campaignJoints;
            bool bird = name == "goose" || name == "hen", hare = name == "hare", horse = name == "riding-horse";
            float high = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(horse ? 2f : 1.15f, horse ? 4.9f : 2.4f, speed));
            motionBlend = Mathf.MoveTowards(motionBlend, Mathf.Clamp01(speed/.35f), dt*4f);
            readyPose = Mathf.MoveTowards(readyPose, ridden ? 0f : 1f, dt*2f);
            phase = Mathf.Repeat(phase + dt * Mathf.Min(2.6f, speed /
                Mathf.Lerp(horse ? 1.75f : bird ? .40f : .65f, horse ? 3.65f : 1.05f, high)) * Mathf.PI*2f, Mathf.PI*2f);
            float cycle = phase / (Mathf.PI*2f);
            float idleClock = t + (root.localPosition.x*12.23f + root.localPosition.z*9.41f) % 17f;
            float idlePhase = Mathf.Repeat(idleClock, 12f);
            float idleBreak = readyPose * Mathf.SmoothStep(0, 1, Mathf.Min(Mathf.InverseLerp(6,7,idlePhase), 1-Mathf.InverseLerp(10,11,idlePhase)));
            float shakeTime = Mathf.Repeat(idleClock+3f, 9.5f);
            float shake = Mathf.Sin(shakeTime*20f) * Mathf.Sin(Mathf.PI * Mathf.Clamp01(shakeTime/.66f));
            var clips = horse || name == "dog" ? DonorMotion(horse ? "horse" : "dog") : null;
            if (clips != null)
            {
                int variation = Mathf.Repeat(idleClock, 24f) < 12f ? 1 : 2;
                float Sample(int channel)
                {
                    float idle = Mathf.Lerp(MotionValue(clips,0,idleClock/3.333f,channel),
                        MotionValue(clips,variation,variation == 1 ? idleClock/3.333f : (idlePhase-6f)/6f,channel), idleBreak);
                    float moving = Mathf.Lerp(MotionValue(clips,3,cycle,channel), MotionValue(clips,4,cycle,channel),high);
                    return Mathf.Lerp(idle,moving,motionBlend);
                }
                CampaignBodyLift = modelHeight * Mathf.Clamp(Sample(0),-2.5f,4f) * .01f;
                b[0].localPosition = campaignBase + Vector3.up*CampaignBodyLift;
                b[0].localRotation = Quaternion.Euler(Sample(1),0,0);
                b[1].localRotation = Quaternion.Euler(Sample(2),Sample(3)+shake*7f*(1-motionBlend),0);
                b[2].localRotation = Quaternion.Euler(Sample(4),Sample(5)+shake*5f*(1-motionBlend),0);
                b[11].localRotation = Quaternion.Euler(Sample(6), Sample(7) + Mathf.Sin(idleClock*5f)*(horse ? 11 : 24), 0);
                for (int i = 0; i < 4; i++)
                {
                    b[3+i*2].localRotation = Quaternion.Euler(Sample(8+i*2),0,0);
                    b[4+i*2].localRotation = Quaternion.Euler(Sample(9+i*2),0,0);
                }
                return;
            }
            float stride = Mathf.Sin(phase);
            float leap = Mathf.Pow(Mathf.Max(0, stride), hare ? 1.4f : 2f);
            CampaignBodyLift = motionBlend * modelHeight * (hare ? .16f*leap : .03f*Mathf.Abs(stride)) +
                modelHeight*.006f*Mathf.Sin(idleClock*2.7f);
            b[0].localPosition = campaignBase + Vector3.up*CampaignBodyLift;
            b[0].localRotation = Quaternion.Euler(motionBlend * (hare ? 10f*stride : high*5f*stride),
                0, motionBlend * (bird ? 5f : 1.5f)*stride);
            float forage = Mathf.Pow(Mathf.Max(0, Mathf.Sin(idleClock*(bird ? 6.2f : 3.8f))),4f)*idleBreak;
            float neck = Mathf.Lerp((bird ? 31f : 15f)*forage + 4f*Mathf.Sin(idleClock*1.35f),
                (bird ? 12f : 5f)*stride, motionBlend);
            b[1].localRotation = Quaternion.Euler(neck, (1-motionBlend)*(8f*Mathf.Sin(idleClock*1.17f) + shake*9f), 0);
            b[2].localRotation = Quaternion.Euler(neck*.42f, (1-motionBlend)*shake*6f, 0);
            for (int i = 0; i < (bird ? 2 : 4); i++)
            {
                float walkOffset = i == 0 ? 0 : i == 1 ? Mathf.PI : i == 2 ? 1.65f : 4.79f;
                float fastOffset = i == 0 ? 0 : i == 1 ? .75f : i == 2 ? 3.1f : 3.85f;
                float offset = hare ? (i < 2 ? 0 : 2.85f) : Mathf.Lerp(walkOffset, fastOffset, high);
                float swing = Mathf.Sin(phase+offset);
                float swingAmount = Mathf.Lerp(bird ? 25 : 21, bird ? 41 : 45, high);
                b[3+i*2].localRotation = Quaternion.Euler(motionBlend*swingAmount*swing,0,0);
                float bend = (i >= 2 ? 1f : -1f) * (hare ? 38f : 22f) * Mathf.Pow(Mathf.Max(0,swing),1.25f);
                b[4+i*2].localRotation = Quaternion.Euler(motionBlend*bend,0,0);
            }
            if (bird)
            {
                float flapTime = Mathf.Repeat(idleClock, 13f);
                float flare = Mathf.Sin(Mathf.PI * Mathf.Clamp01(flapTime/.8f));
                float flap = (20f + 14f*Mathf.Sin(flapTime*21f))*flare*(1-motionBlend) + high*stride*7f;
                b[7].localRotation = Quaternion.Euler(0,0,flap);
                b[8].localRotation = Quaternion.Euler(0,0,-flap);
            }
            else
            {
                float tail = Mathf.Sin(idleClock*(name == "cat" ? 2.2f : 5f))*(name == "cat" ? 21 : 13);
                b[11].localRotation = Quaternion.Euler(4f*Mathf.Sin(idleClock*3.1f),tail,0);
                if (hare)
                {
                    b[12].localRotation = Quaternion.Euler(-12f*stride*motionBlend,0,shake*11f);
                    b[13].localRotation = Quaternion.Euler(-12f*stride*motionBlend,0,-shake*8f);
                }
            }
        }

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
