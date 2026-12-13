using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace AsciiHero
{
    // The compact pack retains the Meshy geometry and albedo, and is shared
    // by all instances of a model in both the lit and ASCII renderers.
    internal static class CampaignModels
    {
        internal enum Form { Person, Bird, Animal, Statue, Stalker }
        internal sealed class Asset
        {
            public Mesh mesh;
            public Material material;
            public Vector3[] joints;
            public int[] parents;
            public float height;
        }

        static readonly Dictionary<string, Asset> assets = new Dictionary<string, Asset>();

        internal static Asset Load(string name, Mats mats, Form form)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (assets.TryGetValue(name, out var existing)) return existing;
            var file = Resources.Load<TextAsset>((form==Form.Stalker?"RatMountain/":"CampaignModels/") + name);
            if (file == null) return null;
            using (var stream = new GZipStream(new MemoryStream(file.bytes), CompressionMode.Decompress))
            using (var reader = new BinaryReader(stream))
            {
                if (reader.ReadUInt32() != 0x314d4841) throw new InvalidDataException("Campaign mesh " + name);
                int count = reader.ReadUInt16(), indexCount = reader.ReadInt32(), textureLength = reader.ReadInt32();
                var texture = new Texture2D(2, 2, TextureFormat.RGB24, true) { name = name };
                texture.LoadImage(reader.ReadBytes(textureLength), true);
                var vertices = new Vector3[count];
                var normals = new Vector3[count];
                var uv = new Vector2[count];
                var indices = new int[indexCount];
                for (int i = 0; i < count; i++)
                    vertices[i] = new Vector3(reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt16()) / 8000f;
                bool repairNormals = false;
                for (int i = 0; i < count; i++)
                {
                    normals[i] = new Vector3(reader.ReadSByte(), reader.ReadSByte(), reader.ReadSByte()).normalized;
                    repairNormals |= normals[i] == Vector3.zero;
                }
                for (int i = 0; i < count; i++)
                    uv[i] = new Vector2(reader.ReadInt16(), reader.ReadInt16()) / 8192f;
                for (int i = 0; i < indexCount; i++) indices[i] = reader.ReadUInt16();
                var mesh = new Mesh { name = name, vertices = vertices, normals = normals, uv = uv, triangles = indices };
                if (repairNormals)
                {
                    mesh.RecalculateNormals();
                    var fallback = mesh.normals;
                    for (int i = 0; i < count; i++)
                        if (normals[i] == Vector3.zero)
                            normals[i] = fallback[i] != Vector3.zero ? fallback[i] : Vector3.up;
                    mesh.normals = normals;
                }
                mesh.RecalculateBounds();
                MeshGen.AddGlyphUV(mesh, false);
                var material = new Material(mats[form == Form.Statue ? "STONE" : "LINEN"]) {
                    name = name, color = Color.white, mainTexture = texture
                };
                material.SetFloat("_AsciiActor", form == Form.Statue ? 0f : 1f);
                material.SetFloat("_GearMaps", 0);
                var cell = material.GetVector("_GlyphCell");
                float size = form == Form.Person ? .021f : form == Form.Bird ? .015f : .024f;
                material.SetVector("_GlyphCell", new Vector4(size, size * 1.38f, cell.z, cell.w));
                var asset = new Asset { mesh = mesh, material = material, height = mesh.bounds.size.y };
                if (form == Form.Stalker) RatGait.Bind(asset,reader);
                if (form == Form.Person) PersonRig(asset, vertices);
                if (form == Form.Bird || form == Form.Animal) AnimalRig(asset, vertices, form == Form.Bird, name);
                assets.Add(name, asset);
                return asset;
            }
        }

        static Vector3 Centre(Vector3[] vertices, Predicate<Vector3> choose, Vector3 fallback)
        {
            var lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var hi = -lo;
            bool found = false;
            foreach (var vertex in vertices)
            {
                if (!choose(vertex)) continue;
                lo = Vector3.Min(lo, vertex);
                hi = Vector3.Max(hi, vertex);
                found = true;
            }
            return found ? (lo + hi) * .5f : fallback;
        }

        static void PersonRig(Asset a, Vector3[] vertices)
        {
            float h = a.height, width = a.mesh.bounds.extents.x;
            bool child = a.mesh.name == "elf-child", rat = a.mesh.name == "zombie-ratman";
            var pelvis = new Vector3(0, h * (child ? .46f : .53f), 0);
            var chest = new Vector3(0, h * .71f, 0);
            var head = Centre(vertices, p => p.y > h * .92f, Vector3.up * h * .92f);
            head.y = h * (child ? .79f : .86f);
            var points = new Vector3[rat ? 18 : 15];
            var parents = new[] { -1, 0, 1, 1, 3, 4, 1, 6, 7, 0, 9, 10, 0, 12, 13 };
            points[0] = pelvis; points[1] = chest; points[2] = head;
            for (int side = 0; side < 2; side++)
            {
                float sign = side == 0 ? 1f : -1f;
                int arm = 3 + side * 3, leg = 9 + side * 3;
                float shoulder = width * .24f, elbow = width * .56f, wrist = width * .84f;
                Vector3 Section(float x, float y, float z)
                {
                    var p = Centre(vertices, v => Mathf.Abs(v.x * sign - x) < width * .042f &&
                        v.y > h * .46f && v.y < h * .88f, new Vector3(sign*x, h*y, z));
                    p.x = sign*x;
                    return p;
                }
                points[arm] = Section(shoulder, .78f, chest.z);
                points[arm].y = Mathf.Clamp(points[arm].y, h * .66f, h * .84f);
                points[arm+1] = Section(elbow, .75f, chest.z);
                points[arm+2] = Section(wrist, .73f, chest.z);
                var foot = Centre(vertices, p => p.x * sign > h * .015f && p.y < h * .095f &&
                    Mathf.Abs(p.z) < h * .24f, new Vector3(sign*h*.075f,h*.05f,0));
                points[leg] = new Vector3(sign * h * .072f, pelvis.y - h * .021f, foot.z * .35f);
                points[leg+1] = new Vector3(foot.x, h * .28f, foot.z * .50f);
                points[leg+2] = new Vector3(foot.x, h * .062f, foot.z);
            }
            if (rat)
            {
                Array.Resize(ref parents, 18);
                for (int i = 0; i < 3; i++)
                {
                    parents[15+i] = i == 0 ? 0 : 14+i;
                    float z = a.mesh.bounds.min.z * (.34f + .24f * i);
                    points[15+i] = Centre(vertices, p => p.z < z && p.y < h * .56f,
                        new Vector3(0, h * (.35f - .10f*i), z));
                    points[15+i].z = z;
                }
            }
            Setup(a, points, parents, (p, j) =>
            {
                if (j >= 15) return p.z < -h*.14f && p.y < h*.56f;
                if (rat && p.z < -h*.22f && p.y < h*.51f) return j == 0;
                if (j == 2) return p.y >= points[2].y - h*.055f;
                if (j >= 9) return p.y < pelvis.y + h*.061f &&
                    (j < 12 ? p.x >= -h*.025f : p.x <= h*.025f);
                if (j >= 3) return p.y > h*.44f && p.y < h*.89f &&
                    (j < 6 ? p.x > width*.18f : p.x < -width*.18f);
                return (p.y > pelvis.y-h*.11f || j == 0) && (p.y < points[2].y + h*.07f || j == 1) &&
                    (Mathf.Abs(p.x) < width*.41f || p.y < h*.49f);
            });
        }

        static void AnimalRig(Asset a, Vector3[] v, bool bird, string name)
        {
            float h = a.height, d = a.mesh.bounds.extents.z;
            float legTop = h * (bird ? .43f : name == "riding-horse" ? .51f : .38f);
            var points = new List<Vector3> {
                new Vector3(0, h*.55f, 0), new Vector3(0, h*.60f, d*.31f), new Vector3(0, h*.79f, d*.50f)
            };
            var parents = new List<int> { -1, 0, 1 };
            for (int row = 0; row < (bird ? 1 : 2); row++)
            for (int side = 0; side < 2; side++)
            {
                float sign = side == 0 ? 1f : -1f;
                float depth = row == 0 ? 1f : -1f;
                var paw = Centre(v, p => p.x * sign >= 0 && p.y < legTop*.54f && (bird || p.z * depth > 0),
                    new Vector3(sign*a.mesh.bounds.extents.x*.48f,legTop*.22f,d*depth*.49f));
                int parent = points.Count;
                parents.Add(0); points.Add(new Vector3(paw.x, legTop, paw.z));
                parents.Add(parent); points.Add(new Vector3(paw.x, legTop * .49f, paw.z));
            }
            if (!bird)
            {
                parents.Add(0);
                points.Add(new Vector3(0, h*.54f, -d*.69f));
            }
            if (bird || name == "hare")
            {
                for (int i = 0; i < 2; i++)
                {
                    float sign = i == 0 ? 1f : -1f;
                    parents.Add(bird ? 0 : 2);
                    points.Add(bird
                        ? new Vector3(sign*a.mesh.bounds.extents.x*.73f,h*.58f,-d*.13f)
                        : new Vector3(sign*a.mesh.bounds.extents.x*.26f,h*.84f,d*.42f));
                }
            }
            Setup(a, points.ToArray(), parents.ToArray(), (p,j) =>
            {
                if (j == 0) return true;
                if (j == 1 || j == 2) return p.z > d*.07f && p.y > h*.45f;
                if (!bird && j == 11) return p.z < -d*.67f && p.y > legTop*.8f;
                if (bird && j >= 7) return (j == 7 ? p.x : -p.x) > a.mesh.bounds.extents.x*.48f &&
                    p.y > h*.41f && p.y < h*.72f && p.z < d*.26f && p.z > -d*.64f;
                if (!bird && j >= 12) return (j == 12 ? p.x : -p.x) > 0 && p.y > h*.83f && p.z > d*.07f;
                int leg = (j-3)/2;
                return p.y < legTop*1.22f && (leg%2 == 0 ? p.x >= 0 : p.x <= 0) &&
                    (bird || (leg < 2 ? p.z >= 0 : p.z <= 0));
            });
        }

        static void Setup(Asset a, Vector3[] points, int[] parents, Func<Vector3,int,bool> eligible)
        {
            a.joints = points; a.parents = parents;
            var ends = (Vector3[])points.Clone();
            var hasEnd = new bool[points.Length];
            for (int i = 1; i < points.Length; i++)
            {
                int j = parents[i];
                if (hasEnd[j]) continue;
                ends[j] = points[i];
                hasEnd[j] = true;
            }
            var vertices = a.mesh.vertices;
            var weights = new BoneWeight[vertices.Length];
            var bind = new Matrix4x4[points.Length];
            for (int j = 0; j < points.Length; j++) bind[j] = Matrix4x4.Translate(-points[j]);
            float soft = a.height * .027f;
            for (int i = 0; i < vertices.Length; i++)
            {
                var p = vertices[i];
                int first = 0, second = 0;
                float best = float.MaxValue, next = float.MaxValue;
                for (int j = 0; j < points.Length; j++)
                {
                    if (!eligible(p,j)) continue;
                    var direction = ends[j] - points[j];
                    float along = Mathf.Clamp01(Vector3.Dot(p-points[j], direction) / Mathf.Max(.000001f, direction.sqrMagnitude));
                    float score = (p - points[j] - direction*along).sqrMagnitude;
                    if (score < best) { next = best; second = first; best = score; first = j; }
                    else if (score < next) { next = score; second = j; }
                }
                float balance = next < float.MaxValue ? .5f * (1f - Mathf.Clamp01((Mathf.Sqrt(next) - Mathf.Sqrt(best)) / soft)) : 0f;
                weights[i] = new BoneWeight { boneIndex0 = first, boneIndex1 = second, weight0 = 1f-balance, weight1 = balance };
            }
            a.mesh.bindposes = bind;
            a.mesh.boneWeights = weights;
        }

        internal static Transform[] Attach(Asset a, Transform root)
        {
            if (a.joints == null)
            {
                MeshGen.Obj(a.mesh, a.material, root, Vector3.zero, Quaternion.identity);
                return null;
            }
            var bones = new Transform[a.joints.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                int p = a.parents[i];
                bones[i] = new GameObject("Joint " + i).transform;
                bones[i].SetParent(p < 0 ? root : bones[p], false);
                bones[i].localPosition = a.joints[i] - (p < 0 ? Vector3.zero : a.joints[p]);
            }
            var r = root.gameObject.AddComponent<SkinnedMeshRenderer>();
            r.sharedMesh = a.mesh; r.sharedMaterial = a.material;
            r.bones = bones; r.rootBone = root;
            var bounds = a.mesh.bounds;
            bounds.Expand(a.height * .6f);
            r.localBounds = bounds;
            r.updateWhenOffscreen = false;
            return bones;
        }
    }

    internal sealed class CampaignPose : MonoBehaviour
    {
        Transform actor, pelvis;
        Transform[] joints, motion;
        Quaternion[] rest, align;
        Vector3 pelvisAt, relative;
        int role;
        float phase;

        internal void Bind(Character character, CampaignModels.Asset asset, string name)
        {
            actor = character.go.transform;
            joints = CampaignModels.Attach(asset, transform);
            var human = character.human;
            pelvis = human.Bone("root");
            pelvisAt = actor.InverseTransformPoint(pelvis.position);
            relative = joints[0].localPosition;
            motion = new Transform[15];
            rest = new Quaternion[motion.Length];
            align = new Quaternion[motion.Length];
            var end = new Transform[motion.Length];
            motion[0] = pelvis; motion[1] = human.Bone("spine03"); motion[2] = human.Bone("head");
            string positive = actor.InverseTransformPoint(human.Bone("upperarm01.L").position).x > 0 ? "L" : "R";
            for (int side = 0; side < 2; side++)
            {
                string tag = "." + (side == 0 ? positive : positive == "L" ? "R" : "L");
                int arm = 3 + side*3, leg = 9 + side*3;
                motion[arm] = human.Bone("upperarm01" + tag);
                motion[arm+1] = human.Bone("lowerarm01" + tag);
                motion[arm+2] = human.Bone("wrist" + tag);
                end[arm] = motion[arm+1]; end[arm+1] = motion[arm+2];
                motion[leg] = human.Bone("upperleg01" + tag);
                motion[leg+1] = human.Bone("lowerleg01" + tag);
                motion[leg+2] = human.Bone("foot" + tag);
                end[leg] = motion[leg+1]; end[leg+1] = motion[leg+2];
            }
            for (int i = 0; i < motion.Length; i++)
            {
                align[i] = Quaternion.identity;
                if (motion[i] == null) continue;
                rest[i] = Quaternion.Inverse(actor.rotation) * motion[i].rotation;
                if (end[i] == null) continue;
                var source = actor.InverseTransformVector(end[i].position - motion[i].position);
                align[i] = Quaternion.FromToRotation(asset.joints[i+1] - asset.joints[i], source);
            }
            for (int i = 5; i <= 8; i += 3) align[i] = align[i-1];
            phase = UnityEngine.Random.value * 6.283f;
            role = name == "necromancer" || name == "orc-shaman" || name == "dryad" ? 1 :
                   name == "blacksmith" ? 2 : name == "fisherman" ? 3 : name == "elf-child" ? 4 : 0;
        }

        void LateUpdate()
        {
            if (actor == null || pelvis == null) return;
            joints[0].localPosition = relative + actor.InverseTransformPoint(pelvis.position) - pelvisAt;
            for (int i = 0; i < motion.Length; i++)
                if (motion[i] != null)
                    joints[i].rotation = motion[i].rotation * Quaternion.Inverse(rest[i]) * align[i];
            float t = Time.time + phase;
            if (role != 0)
            {
                float action = Mathf.Pow(Mathf.Max(0, Mathf.Sin(t * (role == 4 ? 1.9f : 1.25f))), 3);
                joints[2].localRotation *= Quaternion.Euler(3*action, 6*Mathf.Sin(t*.61f), 0);
                if (role == 1 || role == 2 || role == 3)
                {
                    joints[3].localRotation *= Quaternion.Euler(-22*action, 0, 0);
                    joints[4].localRotation *= Quaternion.Euler(-38*action, 0, 0);
                }
                else joints[6].localRotation *= Quaternion.Euler(12*action, 0, 0);
            }
            for (int i = 15; i < joints.Length; i++)
                joints[i].localRotation = Quaternion.Euler(0, 12*Mathf.Sin(t*4.8f - i*.8f), 0);
        }
    }
}
