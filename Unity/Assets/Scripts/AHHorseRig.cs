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

            public void Pose(float cycle, int joint, out Vector3 p, out Quaternion q)
            {
                float frame = Mathf.Repeat(cycle,1) * frames;
                int first = Mathf.Min(frames-1,(int)frame);
                int next = (first+1)%frames;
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
            public int[] parents;
            public Vector3[] positions;
            public Quaternion[] rotations;
            public Take[] takes;
            public int saddle, neck;
        }

        static Asset asset;
        readonly Transform root;
        readonly Transform[] joints;
        readonly Matrix4x4 saddleRest, neckRest;
        readonly Vector3[] blendPositions;
        readonly Quaternion[] blendRotations;
        Gait gait;
        float phase, transition, idleClock;

        public float Phase => phase*Mathf.PI*2f;

        HorseRig(Asset source, Transform root)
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
            skin.sharedMaterial = source.material;
            skin.bones = joints;
            skin.rootBone = root;
            var bounds = source.mesh.bounds;
            bounds.Expand(.85f);
            skin.localBounds = bounds;
        }

        internal static HorseRig Attach(Transform root, Mats mats)
        {
            if (asset == null)
            {
                var file = Resources.Load<TextAsset>("AnimalMotion/mounted-horse");
                if (file == null) return null;
                asset = Read(file.bytes,mats);
            }
            return new HorseRig(asset,root);
        }

        static Asset Read(byte[] bytes, Mats mats)
        {
            using (var reader = new BinaryReader(new GZipStream(new MemoryStream(bytes),CompressionMode.Decompress)))
            {
                if (reader.ReadUInt32() != 0x31304852) throw new InvalidDataException("Mounted horse rig");
                int vertexCount = reader.ReadUInt16(), indexCount = reader.ReadInt32(), textureSize = reader.ReadInt32();
                int joints = reader.ReadByte();
                var texture = new Texture2D(2,2,TextureFormat.RGB24,true);
                texture.LoadImage(reader.ReadBytes(textureSize),true);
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

                var result = new Asset { mesh=mesh,material=material,parents=new int[joints],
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

        internal void Apply(float speed, float turn, float dt, bool ridden)
        {
            idleClock = speed < .20f ? idleClock+dt : 0;
            Gait target;
            if (speed > (gait == Gait.Sprint ? 4.85f : 5.3f)) target = Gait.Sprint;
            else if (speed > (gait == Gait.Canter ? 2.0f : 2.35f)) target = Gait.Canter;
            else if (speed < .85f && Mathf.Abs(turn) > .47f) target = turn > 0 ? Gait.TurnRight : Gait.TurnLeft;
            else if (speed > .18f) target = Gait.Walk;
            else target = Mathf.Repeat(idleClock,13f) > (ridden ? 10.5f : 8f) ? Gait.IdleAlt : Gait.Idle;

            if (target != gait)
            {
                for (int i = 0; i < joints.Length; i++)
                {
                    blendPositions[i] = joints[i].localPosition;
                    blendRotations[i] = joints[i].localRotation;
                }
                if (target == Gait.IdleAlt || target == Gait.TurnLeft || target == Gait.TurnRight) phase = 0;
                transition = 0;
                gait = target;
            }
            var clip = asset.takes[(int)gait];
            float naturalSpeed = gait == Gait.Walk ? 1.6f : gait == Gait.Canter ? 3.7f : 10.8f;
            bool moving = gait == Gait.Walk || gait == Gait.Canter || gait == Gait.Sprint;
            float rate = moving ? Mathf.Clamp(speed/naturalSpeed,.44f,1.56f) : 1;
            Take turning = null;
            float steer = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.12f,.72f,Mathf.Abs(turn)));
            if (moving && steer > 0 && asset.takes.Length > (int)Gait.SprintRight)
            {
                int left = gait == Gait.Walk ? (int)Gait.WalkLeft
                    : gait == Gait.Canter ? (int)Gait.CanterLeft : (int)Gait.SprintLeft;
                turning = asset.takes[left+(turn > 0 ? 1 : 0)];
            }
            phase = Mathf.Repeat(phase + dt*rate/clip.duration,1);
            transition = Mathf.MoveTowards(transition,1,dt*5);
            float weight = Mathf.SmoothStep(0,1,transition);
            for (int i = 0; i < joints.Length; i++)
            {
                clip.Pose(phase,i,out var p,out var q);
                if (turning != null)
                {
                    turning.Pose(phase,i,out var bankPosition,out var bankRotation);
                    p = Vector3.Lerp(p,bankPosition,steer);
                    q = Quaternion.Slerp(q,bankRotation,steer);
                }
                if (asset.parents[i] == 255)
                {
                    p.x = asset.positions[i].x + Mathf.Clamp(p.x-asset.positions[i].x,-.065f,.065f);
                    p.z = asset.positions[i].z + Mathf.Clamp(p.z-asset.positions[i].z,-.085f,.085f);
                }
                joints[i].SetLocalPositionAndRotation(Vector3.Lerp(blendPositions[i],p,weight),
                    Quaternion.Slerp(blendRotations[i],q,weight));
            }
        }
    }
}
