using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace AsciiHero
{
    // Actor pivot is on the ground, +Z forward. The imported rig faces -Z
    // and its flight take contains altitude. Drive the pelvis from the shot.
    internal sealed class AshDragon
    {
        const float Metres = 37f;
        readonly CineDragon rig;
        readonly int pelvis, lowerNeck, upperNeck, skull, jaw, breath, leftEye, rightEye;
        internal readonly Transform root,head;
        internal Vector3 Mouth { get; private set; }
        internal Vector3 Eye(int side)=>rig.bones[side<0 ? leftEye : rightEye].position;

        int Joint(string name)
        {
            int id=rig.Bone(name);
            if(id<0) throw new InvalidDataException("Wyvern joint missing: "+name);
            return id;
        }

        internal AshDragon(Transform stage,Mats mats)
        {
            var data=Resources.Load<TextAsset>("Ashfall/Wyvern");
            var tex=Resources.Load<Texture2D>("Ashfall/WyvernAlbedo");
            if(data==null || tex==null) throw new InvalidDataException("Missing Ashfall wyvern resources");
            root=new GameObject("Ashfall wyvern").transform;
            root.SetParent(stage,false);
            using(var src=new MemoryStream(data.bytes,false))
            using(var gzip=new GZipStream(src,CompressionMode.Decompress))
            using(var reader=new BinaryReader(new BufferedStream(gzip,65536)))
                rig=CineDragon.Load(reader,tex,mats["LEATHER2"],Metres);
            var model=rig.root.transform;
            model.SetParent(root,false);
            model.localRotation=Quaternion.Euler(0,180,0);
            pelvis=Joint("pelvis.");lowerNeck=Joint("neck_04.");upperNeck=Joint("neck_08.");
            skull=Joint("head.");head=rig.bones[skull];jaw=Joint("jaw_01.");
            breath=Joint("fireBreath.");leftEye=Joint("l_eye.");rightEye=Joint("r_eye.");
            rig.smr.sharedMaterial.SetVector("_GlyphCell",new Vector4(.056f,.083f,0,0));
            GlyphLayer.Build(rig.root,trackPairs:false,cacheScenery:false);
        }

        internal void Pose(float flyTime,float idleTime,float flight,float impact,float inhale,float attack,float recoil)
        {
            // Both takes are trimmed. Hold their endpoints instead of wrapping mid-shot.
            rig.Pose("flying",flyTime,"idle",idleTime,1-flight,false,false);
            float lift=18*inhale-10*attack+31*recoil-6*impact;
            rig.Turn(lowerNeck,Quaternion.Euler(lift*.36f,-recoil*9,0));
            rig.Turn(upperNeck,Quaternion.Euler(lift*.34f,0,4*recoil));
            rig.Turn(skull,Quaternion.Euler(lift*.30f,0,0));
            // fireBreath is parented to the mandible. Sample it before the
            // jaw opens so the jet originates between the rows of teeth.
            Vector3 nozzle=rig.BoneP(breath)+rig.BoneR(breath)*Vector3.right*(.0225f*Metres);
            rig.Turn(jaw,Quaternion.Euler(-4-21*inhale-29*attack-23*recoil-8*impact,0,0));
            rig.Apply();
            var model=rig.root.transform;
            float clearance=Metres*.051f;
            model.localPosition=Vector3.up*clearance-model.localRotation*rig.BoneP(pelvis);
            Mouth=model.TransformPoint(nozzle);
        }
    }
}
