using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace AsciiHero
{
    // The campaign horse uses its complete Meshy skin and animation rig.
    // The compact asset stores the source clips retargeted to this skin at 30 fps.
    sealed class HorseRig
    {
        enum Gait { Idle, IdleAlt, Walk, Canter, Sprint, TurnLeft, TurnRight,
            WalkLeft, WalkRight, CanterLeft, CanterRight, SprintLeft, SprintRight }

        sealed class Take
        {
            public int frames;
            public float duration;
            public Vector3[] positions;
            public Quaternion[] rotations;

            public void Pose(float cycle, int joint, out Vector3 p, out Quaternion q, bool loop = true)
            {
                float frame = loop ? Mathf.Repeat(cycle,1)*frames : Mathf.Clamp01(cycle)*(frames-1);
                int first = Mathf.Min(frames-1,(int)frame);
                int next = loop ? (first+1)%frames : Mathf.Min(first+1,frames-1);
                float weight = frame-first;
                int offset = joint*frames;
                p = Vector3.Lerp(positions[offset+first],positions[offset+next],weight);
                q = Quaternion.Slerp(rotations[offset+first],rotations[offset+next],weight);
            }
        }

        sealed class Asset
        {
            public Mesh mesh;
            public Material material;
            public byte[] coatImage;
            public int[] parents;
            public Vector3[] positions;
            public Quaternion[] rotations;
            public Take[] takes;
            public int saddle, neck;
        }

        static Asset asset;
        static Material whiteCoat;
        readonly Transform root;
        readonly Transform[] joints;
        readonly Matrix4x4 saddleRest, neckRest;
        readonly Vector3[] blendPositions;
        readonly Quaternion[] blendRotations;
        Gait gait;
        float stridePhase, actionPhase, transition = 1, idleClock, gaitSpeed;

        public float Phase => stridePhase*Mathf.PI*2f;

        HorseRig(Asset source, Transform root, Material material)
        {
            this.root = root;
            int length = source.positions.Length;
            joints = new Transform[length];
            blendPositions = new Vector3[length];
            blendRotations = new Quaternion[length];
            for (int j = 0; j < length; j++) joints[j] = new GameObject("Horse joint "+j).transform;
            for (int j = 0; j < length; j++)
            {
                joints[j].SetParent(source.parents[j] == 255 ? root : joints[source.parents[j]],false);
                blendPositions[j] = source.positions[j];
                blendRotations[j] = source.rotations[j];
                joints[j].SetLocalPositionAndRotation(source.positions[j],source.rotations[j]);
            }
            var bind = new Matrix4x4[length];
            for (int j = 0; j < length; j++) bind[j] = joints[j].worldToLocalMatrix * root.localToWorldMatrix;
            saddleRest = bind[source.saddle];
            neckRest = bind[source.neck];
            source.mesh.bindposes = bind;
            var skin = root.gameObject.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh = source.mesh;
            skin.sharedMaterial = material;
            skin.bones = joints;
            skin.rootBone = root;
            var bounds = source.mesh.bounds;
            bounds.Expand(.85f);
            skin.localBounds = bounds;
        }

        internal static HorseRig Attach(Transform root, Mats mats, bool white)
        {
            if (asset == null)
            {
                var file = Resources.Load<TextAsset>("AnimalMotion/mounted-horse");
                if (file == null) return null;
                asset = Read(file.bytes,mats);
            }
            if (white && whiteCoat == null)
            {
                var coat = new Texture2D(2,2,TextureFormat.RGB24,true);
                coat.LoadImage(asset.coatImage,false);
                var pixels = coat.GetPixels32();
                for (int i=0;i<pixels.Length;i++)
                {
                    var color = pixels[i];
                    if (color.r <= color.g + 14 || color.g <= color.b + 5 || color.r < 80) continue;
                    byte gray = (byte)Mathf.Min(255, 158 + color.r * .36f + color.g * .12f);
                    pixels[i] = new Color32(gray, gray, (byte)(gray-4), 255);
                }
                coat.SetPixels32(pixels);
                coat.Apply(true,true);
                whiteCoat = new Material(asset.material) { name="White campaign horse", mainTexture=coat };
            }
            return new HorseRig(asset,root,white ? whiteCoat : asset.material);
        }

        static Asset Read(byte[] bytes, Mats mats)
        {
            using (var reader = new BinaryReader(new GZipStream(new MemoryStream(bytes),CompressionMode.Decompress)))
            {
                if (reader.ReadUInt32() != 0x31304852) throw new InvalidDataException("Mounted horse rig");
                int vertexCount = reader.ReadUInt16(), indexCount = reader.ReadInt32(), textureSize = reader.ReadInt32();
                int joints = reader.ReadByte();
                var texture = new Texture2D(2,2,TextureFormat.RGB24,true);
                byte[] coatImage = reader.ReadBytes(textureSize);
                texture.LoadImage(coatImage,true);
                var vertices = new Vector3[vertexCount];
                var normals = new Vector3[vertexCount];
                var uv = new Vector2[vertexCount];
                var indices = new int[indexCount];
                var weights = new BoneWeight[vertexCount];
                Vector3 Position() => new Vector3(reader.ReadInt16(),reader.ReadInt16(),reader.ReadInt16())/8000f;
                Quaternion Rotation() => Quaternion.Normalize(new Quaternion(reader.ReadInt16(),reader.ReadInt16(),
                    reader.ReadInt16(),reader.ReadInt16()));
                for (int i = 0; i < vertexCount; i++) vertices[i] = Position();
                for (int i = 0; i < vertexCount; i++)
                    normals[i] = new Vector3(reader.ReadSByte(),reader.ReadSByte(),reader.ReadSByte()).normalized;
                for (int i = 0; i < vertexCount; i++) uv[i] = new Vector2(reader.ReadInt16(),reader.ReadInt16())/8192f;
                for (int i = 0; i < indexCount; i++) indices[i] = reader.ReadUInt16();
                for (int i = 0; i < vertexCount; i++)
                    weights[i] = new BoneWeight { boneIndex0=reader.ReadByte(),boneIndex1=reader.ReadByte(),
                        boneIndex2=reader.ReadByte(),boneIndex3=reader.ReadByte() };
                for (int i = 0; i < vertexCount; i++)
                {
                    var w = weights[i];
                    float a = reader.ReadByte(), b = reader.ReadByte(), c = reader.ReadByte(), d = reader.ReadByte();
                    float total = Mathf.Max(1,a+b+c+d);
                    w.weight0=a/total; w.weight1=b/total; w.weight2=c/total; w.weight3=d/total;
                    weights[i] = w;
                }
                var mesh = new Mesh { name="Campaign horse",vertices=vertices,normals=normals,uv=uv,triangles=indices,boneWeights=weights };
                MeshGen.AddGlyphUV(mesh,false);
                mesh.RecalculateBounds();
                var material = new Material(mats["LINEN"]) { name="Campaign horse", color=Color.white, mainTexture=texture };
                material.SetFloat("_AsciiActor",1);
                material.SetFloat("_GearMaps",0);
                var cell = material.GetVector("_GlyphCell");
                material.SetVector("_GlyphCell",new Vector4(.024f,.033f,cell.z,cell.w));

                var result = new Asset { mesh=mesh,material=material,coatImage=coatImage,parents=new int[joints],
                    positions=new Vector3[joints],rotations=new Quaternion[joints] };
                for (int j = 0; j < joints; j++)
                {
                    result.parents[j] = reader.ReadByte();
                    result.positions[j] = Position();
                    result.rotations[j] = Rotation();
                }
                result.saddle = reader.ReadByte();
                result.neck = reader.ReadByte();
                result.takes = new Take[reader.ReadByte()];
                for (int i = 0; i < result.takes.Length; i++)
                {
                    var take = new Take { frames=reader.ReadUInt16(),duration=reader.ReadSingle() };
                    take.positions = new Vector3[take.frames*joints];
                    take.rotations = new Quaternion[take.frames*joints];
                    for (int j = 0; j < joints; j++)
                    {
                        int offset = j*take.frames;
                        for (int f = 0; f < take.frames; f++) take.positions[offset+f] = Position();
                        for (int f = 0; f < take.frames; f++) take.rotations[offset+f] = Rotation();
                    }
                    result.takes[i] = take;
                }
                return result;
            }
        }

        internal Vector3 RidePoint(Vector3 neutral)
        {
            return neutral.z > .2f ? joints[asset.neck].TransformPoint(neckRest.MultiplyPoint3x4(neutral)) :
                joints[asset.saddle].TransformPoint(saddleRest.MultiplyPoint3x4(neutral));
        }

        internal void Apply(float speed, float turn, float dt, bool ridden, int pivot)
        {
            gaitSpeed = Mathf.Lerp(gaitSpeed,speed,1-Mathf.Exp(-dt*11f));
            idleClock = speed < .20f && pivot == 0 ? idleClock+dt : 0;
            Gait target = pivot < 0 ? Gait.TurnLeft : pivot > 0 ? Gait.TurnRight
                : speed > (gait == Gait.Walk ? .12f : .23f) || gaitSpeed > .42f ? Gait.Walk
                : Mathf.Repeat(idleClock,13f) > (ridden ? 10.5f : 8f) ? Gait.IdleAlt : Gait.Idle;

            bool turningInPlace = target == Gait.TurnLeft || target == Gait.TurnRight;
            if (target != gait)
            {
                for (int i = 0; i < joints.Length; i++)
                {
                    blendPositions[i] = joints[i].localPosition;
                    blendRotations[i] = joints[i].localRotation;
                }
                actionPhase = 0;
                transition = 0;
                gait = target;
            }

            // Keep a shared stride phase when crossing speed thresholds so the next
            // gait blends in on a corresponding footfall instead of restarting.
            float canter = Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.75f,3.35f,gaitSpeed));
            float sprint = Mathf.SmoothStep(0,1,Mathf.InverseLerp(4.35f,6.1f,gaitSpeed));
            Gait first = sprint > 0 ? Gait.Canter : Gait.Walk;
            Gait second = sprint > 0 ? Gait.Sprint : Gait.Canter;
            float change = sprint > 0 ? sprint : canter;
            bool travel = gait == Gait.Walk;
            if (travel)
            {
                float cycles = Mathf.Lerp(CyclesPerSecond(first),CyclesPerSecond(second),change);
                stridePhase = Mathf.Repeat(stridePhase+cycles*dt,1);
            }
            else
                actionPhase += dt / asset.takes[(int)gait].duration * (turningInPlace ? 1.25f : 1f);

            transition = Mathf.MoveTowards(transition,1,dt/(turningInPlace ? .25f : .34f));
            float weight = Mathf.SmoothStep(0,1,transition);
            float bank = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.08f,.75f,Mathf.Abs(turn)));
            for (int i = 0; i < joints.Length; i++)
            {
                Vector3 p;
                Quaternion q;
                if (travel)
                {
                    SampleStride(first,turn,bank,i,out p,out q);
                    if (change > 0)
                    {
                        SampleStride(second,turn,bank,i,out var nextPosition,out var nextRotation);
                        p = Vector3.Lerp(p,nextPosition,change);
                        q = Quaternion.Slerp(q,nextRotation,change);
                    }
                }
                else asset.takes[(int)gait].Pose(actionPhase,i,out p,out q,!turningInPlace);
                if (asset.parents[i] == 255)
                {
                    p.x = asset.positions[i].x + Mathf.Clamp(p.x-asset.positions[i].x,-.065f,.065f);
                    p.z = asset.positions[i].z + Mathf.Clamp(p.z-asset.positions[i].z,-.085f,.085f);
                }
                joints[i].SetLocalPositionAndRotation(Vector3.Lerp(blendPositions[i],p,weight),
                    Quaternion.Slerp(blendRotations[i],q,weight));
            }
        }

        float CyclesPerSecond(Gait run)
        {
            float referenceSpeed = run == Gait.Walk ? 1.6f : run == Gait.Canter ? 3.7f : 10.8f;
            return Mathf.Clamp(gaitSpeed/referenceSpeed,.32f,1.56f)/asset.takes[(int)run].duration;
        }

        void SampleStride(Gait run, float turn, float bank, int joint, out Vector3 p, out Quaternion q)
        {
            asset.takes[(int)run].Pose(stridePhase,joint,out p,out q);
            if (bank <= 0 || asset.takes.Length <= (int)Gait.SprintRight) return;
            int left = run == Gait.Walk ? (int)Gait.WalkLeft
                : run == Gait.Canter ? (int)Gait.CanterLeft : (int)Gait.SprintLeft;
            asset.takes[left+(turn > 0 ? 1 : 0)].Pose(stridePhase,joint,out var curvedPosition,out var curvedRotation);
            p = Vector3.Lerp(p,curvedPosition,bank);
            q = Quaternion.Slerp(q,curvedRotation,bank);
        }
    }
}
