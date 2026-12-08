using System.Collections.Generic;
using UnityEngine;

namespace AsciiHero
{
    public partial class StoryLocation
    {
        readonly List<Rect> cultivatedCampaignPlots = new List<Rect>();
        readonly Dictionary<long,List<Rect>> reservedCampaignFootprints = new Dictionary<long,List<Rect>>();

        void IndexCampaignProps()
        {
            foreach (var prop in map.layoutProps)
            {
                if (prop.kind == "forest" || prop.kind == "pen" || prop.kind == "goose" || prop.kind == "chicken" ||
                    prop.kind == "river" || prop.kind == "pond" || prop.kind == "reed" || prop.kind == "lily" ||
                    prop.kind == "fishing_station") continue;
                var r = prop.rect;
                for (int z = Mathf.FloorToInt(r.yMin / 10); z <= Mathf.FloorToInt(r.yMax / 10); z++)
                for (int x = Mathf.FloorToInt(r.xMin / 10); x <= Mathf.FloorToInt(r.xMax / 10); x++)
                {
                    long key = Key(x,z);
                    if (!reservedCampaignFootprints.TryGetValue(key,out var list))
                        reservedCampaignFootprints[key] = list = new List<Rect>();
                    list.Add(r);
                }
            }
        }

        bool CampaignReserved(Vector2 point)
        {
            foreach (var extra in mapDecorationFootprints)
                if (extra.Contains(point)) return true;
            if (!reservedCampaignFootprints.TryGetValue(Key(Mathf.FloorToInt(point.x/10),Mathf.FloorToInt(point.y/10)),out var list))
                return false;
            foreach (var rect in list) if (rect.Contains(point)) return true;
            return false;
        }

        static bool CampaignBuilding(string kind) => kind.StartsWith("house") || kind == "stable" ||
            kind == "watchtower" || kind == "smithy" || kind == "inn" || kind == "hut" || kind == "belltower" || kind == "mill";

        internal sealed class CampaignAnimal
        {
            public AnimalModel rig;
            public Vector2 home, point, target;
            public Rect? pen;
            public float pace, phase, pause, call;
            public float slopePitch, slopeRoll;
            public string model;
            public bool goose, bird, moving, ridden, whiteHorse;
            public float radius;
        }

        sealed class SwayingPlant
        {
            public Transform root;
            public Quaternion rest;
            public float phase, flexibility;
            public Vector2 bend, velocity;
        }

        readonly List<CampaignAnimal> campaignAnimals = new List<CampaignAnimal>();
        readonly List<SwayingPlant> swayingPlants = new List<SwayingPlant>();
        readonly List<Vector2> flowerPatches = new List<Vector2>();
        System.Random lifeRandom;
        float lastLifeT = -1;
        Transform campaignStatue;
        Vector3 statueRest;
        float statueProgress;
        float LifeRange(float min, float max) => Mathf.Lerp(min,max,(float)lifeRandom.NextDouble());

        void RegisterSway(GameObject plant, float flexibility)
        {
            swayingPlants.Add(new SwayingPlant {
                root=plant.transform, rest=plant.transform.localRotation, phase=Rr(0,6.28f),
                flexibility=flexibility
            });
        }

        void BuildCampaignWildlife(Mats mats)
        {
            lifeRandom = new System.Random(6119);
            foreach (var prop in map.layoutProps)
            {
                bool whiteHorse = prop.kind == "white-horse";
                bool goose = prop.kind == "goose", birdModel = goose || prop.kind == "chicken";
                if (!whiteHorse && !birdModel && prop.kind != "dog" && prop.kind != "cat" && prop.kind != "hare" &&
                    prop.kind != "rideable-pig" && prop.kind != "riding-horse") continue;
                string model = whiteHorse ? "riding-horse" : prop.kind == "chicken" ? "hen" : prop.kind;
                bool large = model == "rideable-pig" || model == "riding-horse";
                Vector2 home = prop.rect.center;
                Rect? pen = null;
                foreach (var enclosure in map.layoutProps)
                {
                    if (enclosure.kind != "pen" || !birdModel) continue;
                    var r = enclosure.rect;
                    if (DistanceToRect(home,r) > 2.4f) continue;
                    pen = Rect.MinMaxRect(r.xMin+.6f,r.yMin+.6f,r.xMax-.6f,r.yMax-.6f);
                    home = new Vector2(Mathf.Clamp(home.x,pen.Value.xMin,pen.Value.xMax-.01f),
                        Mathf.Clamp(home.y,pen.Value.yMin,pen.Value.yMax-.01f));
                    break;
                }
                var bird = new CampaignAnimal {
                    home=home, point=home, target=home, pen=pen, goose=goose, bird=birdModel, model=model, whiteHorse=whiteHorse,
                    radius=large ? .44f : .19f,
                    pace=birdModel ? LifeRange(.43f,.77f) : LifeRange(.65f,1.10f),
                    phase=LifeRange(0,6.28f), pause=LifeRange(.1f,1.8f), call=LifeRange(3f,18f)
                };
                if (!AnimalCanStand(bird,home))
                {
                    bool found = false;
                    for (int attempt = 0; attempt < 36 && !found; attempt++)
                    {
                        var p = home + new Vector2(LifeRange(-3f,3f),LifeRange(-3f,3f));
                        if (!AnimalCanStand(bird,p)) continue;
                        bird.home = bird.point = bird.target = p;
                        found = true;
                    }
                    if (!found) continue;
                }
                bird.rig = AnimalModel.PlaceCampaign(model, mats, root.transform, MeadowPoint(bird.point), birdModel, whiteHorse);
                if (bird.rig == null && birdModel)
                    bird.rig = AnimalModel.Place(goose ? "duck" : "hen",mats,root.transform,MeadowPoint(bird.point));
                if (bird.rig != null)
                {
                    bird.rig.root.localRotation = Quaternion.Euler(0,LifeRange(0,360),0);
                    campaignAnimals.Add(bird);
                }
            }
        }

        internal int LanMountIndex(CampaignAnimal animal) => campaignAnimals.IndexOf(animal)+1;

        internal CampaignAnimal LanMount(int index)
        {
            if (index<1 || index>campaignAnimals.Count) return null;
            var animal=campaignAnimals[index-1];
            return animal.model=="riding-horse" || animal.model=="rideable-pig" ? animal : null;
        }

        internal CampaignAnimal MountNear(Vector3 world)
        {
            CampaignAnimal nearest = null;
            float best = 2.15f * 2.15f;
            foreach (var animal in campaignAnimals)
            {
                if (animal.model != "riding-horse" && animal.model != "rideable-pig") continue;
                if (animal.ridden || animal.pen.HasValue) continue;
                var delta = animal.rig.root.position - world;
                float distance = delta.x*delta.x + delta.z*delta.z;
                if (distance >= best || !SightW(world, animal.rig.root.position)) continue;
                nearest = animal; best = distance;
            }
            return nearest;
        }

        internal void Ride(CampaignAnimal animal, Vector3 at, float heading, float speed, float dt, float time, float turn, int pivot)
        {
            animal.point = ToMap(at);
            animal.rig.root.localPosition = at - origin;
            var yaw = Quaternion.Euler(0,heading*Mathf.Rad2Deg,0);
            if (animal.model == "riding-horse")
            {
                float HeightAt(Vector3 offset)
                {
                    Vector3 point = at + yaw*offset;
                    return Mathf.Clamp(OnGround(point.x,point.z).y-at.y,-.36f,.36f);
                }
                float pitch = Mathf.Atan2(HeightAt(Vector3.back*.72f)-HeightAt(Vector3.forward*.72f),1.44f);
                float roll = Mathf.Atan2(HeightAt(Vector3.right*.32f)-HeightAt(Vector3.left*.32f),.64f);
                float response = 1-Mathf.Exp(-dt*7f);
                animal.slopePitch = Mathf.Lerp(animal.slopePitch,Mathf.Clamp(pitch*Mathf.Rad2Deg,-14,14),response);
                animal.slopeRoll = Mathf.Lerp(animal.slopeRoll,Mathf.Clamp(roll*Mathf.Rad2Deg,-9,9),response);
            }
            animal.rig.root.localRotation = yaw*Quaternion.Euler(animal.slopePitch,0,animal.slopeRoll);
            animal.rig.AnimateCampaign(animal.model, ref animal.phase, time, speed, dt, true, turn, pivot);
        }

        internal void ReleaseMount(CampaignAnimal animal)
        {
            animal.ridden = false; animal.moving = false;
            animal.slopePitch = animal.slopeRoll = 0;
            animal.home = animal.target = animal.point;
            animal.pause = 1.7f;
        }

        bool AnimalCanStand(CampaignAnimal bird, Vector2 p)
        {
            if (bird.pen.HasValue && !bird.pen.Value.Contains(p)) return false;
            if (!Walk(p) || CampaignDepth(p) > (bird.goose ? .09f : .012f)) return false;
            var local = new Vector2(-p.x,p.y);
            return (CollideRaw(local,bird.radius)-local).sqrMagnitude < .0004f;
        }

        bool ChooseAnimalTarget(CampaignAnimal bird)
        {
            for (int i = 0; i < 10; i++)
            {
                var target = bird.home + new Vector2(LifeRange(-3.8f,3.8f),LifeRange(-3.8f,3.8f));
                if (!AnimalCanStand(bird,target) || (target-bird.point).sqrMagnitude < .5f) continue;
                if (!AnimalCanStand(bird,Vector2.Lerp(bird.point,target,.35f)) ||
                    !AnimalCanStand(bird,Vector2.Lerp(bird.point,target,.72f))) continue;
                bird.target = target;
                return true;
            }
            return false;
        }

        void UpdateCampaignLife(float t)
        {
            float dt = lastLifeT < 0 ? 0 : Mathf.Clamp(t-lastLifeT,0,.045f);
            lastLifeT = t;
            if (dt <= 0) return;
            Vector2 hero = new Vector2(focus.x,focus.z);
            foreach (var bird in campaignAnimals)
            {
                bool near = (new Vector2(-bird.point.x,bird.point.y)-hero).sqrMagnitude < 30f*30f;
                if (bird.rig.root.gameObject.activeSelf != near) bird.rig.root.gameObject.SetActive(near);
                if (!near || bird.ridden) continue;
                if (!bird.moving)
                {
                    bird.pause -= dt;
                    if (bird.pause <= 0)
                    {
                        bird.moving = ChooseAnimalTarget(bird);
                        bird.pause = LifeRange(.7f,2.4f);
                    }
                }
                float gait = 0, speed = 0;
                var fromHero = new Vector2(-bird.point.x,bird.point.y)-hero;
                bool hurry = fromHero.sqrMagnitude < 3.6f && bird.moving &&
                    Vector2.Dot(bird.target-bird.point, new Vector2(-fromHero.x,fromHero.y)) > 0;
                if (bird.moving)
                {
                    var to = bird.target-bird.point;
                    float pace = hurry ? Mathf.Max(1.95f, bird.pace*2.1f) : bird.pace;
                    var step = Vector2.MoveTowards(bird.point,bird.target,pace*dt);
                    if (to.sqrMagnitude < .035f || !AnimalCanStand(bird,step)) bird.moving = false;
                    else
                    {
                        bird.rig.root.localRotation = Quaternion.RotateTowards(bird.rig.root.localRotation,
                            Quaternion.LookRotation(L3(to)),220f*dt);
                        bird.point = step;
                        speed = pace;
                        if (bird.rig.head != null)
                        {
                            bird.phase += dt*(bird.goose ? 11f : 17f);
                            gait = Mathf.Sin(bird.phase);
                        }
                    }
                }
                bird.rig.root.localPosition = MeadowPoint(bird.point);
                bird.rig.AnimateCampaign(bird.model, ref bird.phase, t, speed, dt);
                if (bird.rig.head != null)
                {
                    bird.rig.head.localRotation = bird.moving ? Quaternion.Euler(5*gait,0,3*gait)
                        : Quaternion.Euler(15*Mathf.Max(0,Mathf.Sin(t*4.5f+bird.phase)),8*Mathf.Sin(t*1.6f+bird.phase),0);
                    bird.rig.left.localRotation = Quaternion.Euler(23*gait,0,0);
                    bird.rig.right.localRotation = Quaternion.Euler(-23*gait,0,0);
                }
                bird.call -= dt;
                if (bird.bird && bird.call <= 0)
                {
                    bird.call = LifeRange(15,38);
                    yardSound?.Invoke(bird.goose ? "yard_duck" : "yard_hen",.47f,bird.rig.root.position);
                }
            }

            if (campaignStatue != null && statueProgress < 1f)
            {
                var at = new Vector2(statueRest.x, statueRest.z);
                if (statueProgress > 0 || (at-hero).sqrMagnitude < 9f)
                {
                    statueProgress = Mathf.MoveTowards(statueProgress, 1, dt*.7f);
                    campaignStatue.localPosition = statueRest + Vector3.down * Mathf.Lerp(.25f, 0, Mathf.SmoothStep(0, 1, statueProgress));
                    campaignStatue.localRotation = Quaternion.Euler(0, 16 * (1f - statueProgress), 2f * Mathf.Sin(statueProgress * Mathf.PI));
                }
            }

            if (swayingPlants.Count == 0) return;
            var wind = Shader.GetGlobalVector("_AsciiWind");
            var direction = new Vector2(wind.x,wind.y);
            foreach (var plant in swayingPlants)
            {
                var p = plant.root.localPosition;
                var away = new Vector2(p.x,p.z)-hero;
                float squared = away.sqrMagnitude;
                if (squared > 27f*27f) continue;
                float gust = (.45f + .55f*Mathf.Sin(p.x*.62f+p.z*.51f-wind.w*.37f+plant.phase))*wind.z;
                var target = direction * (gust*plant.flexibility);
                if (squared < .9f)
                    target += away.normalized*(1f-Mathf.Sqrt(squared)/.95f)*31f;
                plant.velocity += ((target-plant.bend)*34f - plant.velocity*8f)*dt;
                plant.bend += plant.velocity*dt;
                plant.root.localRotation = Quaternion.Euler(plant.bend.y,0,-plant.bend.x)*plant.rest;
            }
        }

        Vector2? campaignWard;
        internal bool InsideCampaignWard(Vector3 world, out Vector2 away)
        {
            away = Vector2.zero;
            if (!campaignWard.HasValue) return false;
            var center = ToWorld(campaignWard.Value);
            away = new Vector2(world.x - center.x, world.z - center.z);
            return away.sqrMagnitude < 100f;
        }

        System.Collections.IEnumerator BuildCampaignDecor(Mats mats)
        {
            IndexCampaignProps();
            foreach (var wall in map.walls)
            {
                if (!map.interior) break;
                var delta = wall.b - wall.a;
                if (delta.sqrMagnitude < .01f) continue;
                var at = L3((wall.a + wall.b) / 2, 1.15f);
                var rotation = Quaternion.LookRotation(L3(delta));
                MeshGen.Obj(MeshGen.Box(.18f, 2.3f, delta.magnitude + .04f),
                    NatureLib.SeeThrough(mats["WOOD"]), root.transform, at, rotation, true, "Partition");
            }

            foreach (var prop in map.layoutProps)
            {
                var rect = prop.rect;
                switch (prop.kind)
                {
                    case "puddle":
                        var pool = new Pool { c = rect.center, rx = rect.width / 2, ry = rect.height / 2,
                            depth = .06f };
                        pools.Add(pool);
                        WaterMesh(root.transform, mats, pool);
                        drips.Add(new Vector3(pool.c.x, pool.c.y, Rr(0, 1)));
                        break;
                    case "pond": case "river": case "goose": case "chicken":
                        // The bed, water mesh and roaming birds are built from the same outdoor layout.
                        break;
                    case "reed": case "lily":
                    {
                        var at = rect.center;
                        if (CampaignShore(at) > .25f && prop.kind == "lily")
                            NatureLib.Place("lily",mats,root.transform,L3(at,CampaignWaterLevel+.016f),prop.yaw,Rr(.72f,1.08f),null,false);
                        else if (TryBankPosition(at,out var bank))
                            PlaceBankReed(mats,bank);
                        break;
                    }
                    case "dog": case "cat": case "hare": case "rideable-pig": case "riding-horse": case "white-horse":
                        break;
                    case "earth-ratman-statue":
                    {
                        var a = CampaignModels.Load(prop.kind, mats, CampaignModels.Form.Statue);
                        if (a == null) break;
                        campaignStatue = new GameObject(prop.kind).transform;
                        campaignStatue.SetParent(root.transform, false);
                        statueRest = MeadowPoint(rect.center);
                        campaignStatue.localPosition = statueRest + Vector3.down*.25f;
                        CampaignModels.Attach(a, campaignStatue);
                        colliders.Add(Collider2.Circle(statueRest.x, statueRest.z, .34f));
                        break;
                    }
                    case "doghouse":
                    {
                        var animal = AnimalModel.Place("kennel",mats,root.transform,MeadowPoint(rect.center));
                        if (animal != null) animal.root.localRotation = Quaternion.Euler(0,prop.yaw,0);
                        break;
                    }
                    case "fishing_station":
                        PlaceFishingStation(mats, rect);
                        break;
                    case "bridge":
                        foreach (float z in new[] { rect.yMin + .12f, rect.yMax - .12f })
                        {
                            CampaignBox(mats,root.transform,"Bridge railing","BEAM",L3(new Vector2(rect.center.x,z),.89f),
                                new Vector3(rect.width,.12f,.1f));
                            for (float x = rect.xMin + .25f; x < rect.xMax; x += 2)
                                CampaignBox(mats,root.transform,"Bridge post","WOOD",L3(new Vector2(x,z),.54f),
                                    new Vector3(.14f,.82f,.14f));
                        }
                        break;
                    case "pen":
                        FenceCampaignPen(mats, rect);
                        break;
                    case "garden":
                        cultivatedCampaignPlots.Add(rect);
                        for (float z = rect.yMin + .45f; z < rect.yMax; z += 1.05f)
                        for (float x = rect.xMin + .5f; x < rect.xMax; x += 1.25f)
                        {
                            var at = new Vector2(x, z);
                            if (Walk(at)) NatureLib.Place(((int)(z - rect.yMin) % 2 == 0) ? "carrot" : "lettuce",
                                mats, root.transform, MeadowPoint(at), Rr(0, 360), .6f, null, false);
                        }
                        break;
                    case "forest":
                        for (float z = rect.yMin + 1.4f; z < rect.yMax; z += 2.65f)
                        for (float x = rect.xMin + 1.2f; x < rect.xMax; x += 2.65f)
                        {
                            var at = new Vector2(x + Rr(-.6f,.6f), z + Rr(-.6f,.6f));
                            if (BiomeAt(at) != "meadow" || !Walk(at) || CampaignReserved(at)) continue;
                            bool nearPassage = false;
                            foreach (var passage in passages)
                                if ((at - passage.P(region)).sqrMagnitude < 12f) { nearPassage = true; break; }
                            if (nearPassage) continue;
                            PlaceCampaignModel(mats, rnd.Next(3) == 0 ? "birch3" : "pine2",
                                new Rect(at.x - .45f,at.y - .45f,.9f,.9f), Rr(0,360));
                        }
                        break;
                    case "hut":
                    {
                        var hutCenter = MeadowPoint(rect.center);
                        float radius = rect.width * .5f;
                        MeshGen.Obj(MeshGen.Cylinder(radius, radius, 2.45f, 18),
                            NatureLib.SeeThrough(mats["WOOD"]), root.transform, hutCenter + Vector3.up * 1.225f, Quaternion.identity, true, "Hut wall");
                        MeshGen.Obj(MeshGen.Cylinder(radius * 1.13f, .18f, 2.1f, 18),
                            NatureLib.SeeThrough(mats["ROOF"]), root.transform, hutCenter + Vector3.up * 3.5f, Quaternion.identity, true, "Hut roof");
                        colliders.Add(Collider2.Circle(hutCenter.x,hutCenter.z,radius));
                        occluders.Add(new Vector4(hutCenter.x,hutCenter.z,radius,4.5f));
                        var face = Quaternion.Euler(0,prop.yaw,0);
                        MeshGen.Obj(MeshGen.Box(1.13f,1.98f,.12f), mats["BEAM"], root.transform,
                            hutCenter + face * new Vector3(0,.99f,radius), face, true, "Hut door");
                        break;
                    }
                    case "glow_tree":
                        PlaceCampaignModel(mats,"willow",rect,prop.yaw);
                        var lamp = new GameObject("Dryad light").transform;
                        lamp.SetParent(root.transform,false);
                        lamp.localPosition = MeadowPoint(rect.center,1.8f);
                        var glow = lamp.gameObject.AddComponent<Light>();
                        glow.type = LightType.Point;
                        glow.color = new Color(.44f,.98f,.54f);
                        glow.range = 5f;
                        glow.intensity = 1.3f;
                        GlyphLayer.MakeMotes(lamp,Vector3.zero,Quaternion.identity,Vector3.one,
                            new List<Vector3> { Vector3.zero, new Vector3(.65f,.4f,.3f), new Vector3(-.6f,.2f,-.2f) },
                            new List<Vector2> { Vector2.zero, Vector2.one * .35f, Vector2.one * .72f },1,
                            new Color(.55f,1f,.56f),new Vector4(.075f,0,0,.32f));
                        break;
                    case "table": case "bar": case "bed": case "shelf": case "bench_seat":
                    case "totem": case "ward_totem": case "waystone": case "boat": case "burrow": case "shore_lantern":
                    case "pool_table": case "screen": case "projector":
                    case "stove": case "anvil": case "hearth": case "hatch": case "rug":
                    case "stairs": case "altar": case "spear_rack": case "grate":
                        PlaceCampaignFurniture(mats, prop);
                        break;
                    default:
                        PlaceCampaignModel(mats, prop.kind, rect, prop.yaw);
                        break;
                }
                yield return null;
            }

            if (!outdoor) yield break;
            PlaceCampaignLandmarks(mats);
            BuildCampaignWildlife(mats);
            for (float z = gy0; z < gy0 + gh * CELL; z += 10)
            for (float x = gx0; x < gx0 + gw * CELL; x += 10)
            {
                int canopyCount = bounds.width > 220 ? 7 : 12;
                for (int i = 0; i < canopyCount; i++)
                {
                    var p = new Vector2(x+Rr(.7f,9.3f),z+Rr(.7f,9.3f));
                    if (BiomeAt(p) != "forest" || CampaignReserved(p) || PassageNearby(p) || !Walk(p) || CampaignShore(p) > -.75f) continue;
                    string tree = i%4 == 0 ? "birch3" : i%4 == 1 ? "oak3" : "pine2";
                    float width = Rr(2.6f,4.7f);
                    PlaceCampaignModel(mats,tree,new Rect(p.x-width/2,p.y-width/2,width,width),Rr(0,360));
                }

                for (int i = 0; i < 5; i++)
                {
                    var p = new Vector2(x+Rr(.8f,9.2f),z+Rr(.8f,9.2f));
                    float bank = CampaignShore(p);
                    if (bank > -1.15f && bank < .53f && Walk(p) && BiomeAt(p) != "bridge" && !CampaignReserved(p))
                    {
                        PlaceBankReed(mats,p);
                        continue;
                    }
                    if (!FloraSpot(p)) continue;
                    if (i < 2)
                    {
                        flowerPatches.Add(p);
                        for (int f = 0; f < 4; f++)
                        {
                            var at = p + new Vector2(Rr(-.82f,.82f),Rr(-.82f,.82f));
                            if (!FloraSpot(at)) continue;
                            var flower = NatureLib.Place(f%2 == 0 ? "flowers" : "flower3",mats,root.transform,MeadowPoint(at),
                                Rr(0,360),Rr(.72f,1.16f),null,false);
                            RegisterSway(flower,8f);
                        }
                    }
                    else NatureLib.Place(i == 2 ? "bush1" : i == 3 ? "fern3" : "rock3",mats,root.transform,
                        MeadowPoint(p),Rr(0,360),Rr(.48f,.9f),null,false);
                }
                yield return null;
            }
            yield return BuildCampaignGrass();
            BuildMeadowInsects(mats);
        }

        System.Collections.IEnumerator BuildCampaignGrass()
        {
            var blockers = new Dictionary<long, List<Collider2>>();
            foreach (var collider in colliders)
            {
                float minX = collider.circle ? -collider.x - collider.r : -collider.maxx;
                float maxX = collider.circle ? -collider.x + collider.r : -collider.minx;
                float minZ = collider.circle ? collider.z - collider.r : collider.minz;
                float maxZ = collider.circle ? collider.z + collider.r : collider.maxz;
                for (int z = Mathf.FloorToInt((minZ - .18f) / 4f); z <= Mathf.FloorToInt((maxZ + .18f) / 4f); z++)
                for (int x = Mathf.FloorToInt((minX - .18f) / 4f); x <= Mathf.FloorToInt((maxX + .18f) / 4f); x++)
                {
                    long key = Key(x, z);
                    if (!blockers.TryGetValue(key, out var group)) blockers[key] = group = new List<Collider2>();
                    group.Add(collider);
                }
            }

            var plants = new List<Vector3>(3600);
            var seeds = new List<float>(3600);
            var random = new System.Random(70473);
            float Rand() => (float)random.NextDouble();
            int columns = campaignGroundBounds.width > 220 ? 44 : 60;
            float spacing = 10f / columns;
            // Keep the density field continuous over both render-only and playable land.
            for (float z = gy0 - 8f; z < gy0 + gh * CELL + 8f; z += 10f)
            for (float x = gx0 - 8f; x < gx0 + gw * CELL + 8f; x += 10f)
            {
                plants.Clear();
                seeds.Clear();
                for (int j = 0; j < columns; j++)
                for (int i = 0; i < columns; i++)
                {
                    var p = new Vector2(x + (i + .15f + .7f * Rand()) * spacing, z + (j + .15f + .7f * Rand()) * spacing);
                    string biome = CampaignRenderBiome(p);
                    float bank = -CampaignShore(p);
                    if (biome == "bridge" || bank < .11f) continue;
                    bool backdrop = biome == null;
                    if (backdrop && (!campaignWoodland || LabAt(p.x, p.y) != 1)) continue;
                    float depth = backdrop ? Mathf.Max(0, -SdfAt(p.x, p.y)) : DistanceToRect(p, campaignGroundBounds);
                    if (depth > 15f) continue;

                    float density = 1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(2f, 15f, depth));
                    density *= Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.11f, .52f, bank));
                    if (biome == "road") density *= .36f * RoadVerge(p);
                    if (biome == "sand") density *= Mathf.Lerp(.24f, .75f, Mathf.InverseLerp(.4f, 3f, bank));
                    if (Rand() > density || GrassBlocked(p) || InTavernYard(L3(p))) continue;
                    plants.Add(MeadowPoint(p, backdrop ? -.025f : .018f));
                    seeds.Add(Rand());
                }
                if (plants.Count > 0)
                    GlyphLayer.MakeGrass(plants, seeds, root.transform, Mats.Hex(0x287f3d), Mats.Hex(0x80c75b), 1.52f);
                if (Slicer.Due) yield return null;
            }

            bool GrassBlocked(Vector2 p)
            {
                if (blockers.TryGetValue(Key(Mathf.FloorToInt(p.x / 4f), Mathf.FloorToInt(p.y / 4f)), out var group))
                    foreach (var collider in group)
                    {
                        if (collider.circle)
                        {
                            float radius = collider.r + .08f;
                            if ((new Vector2(-p.x - collider.x, p.y - collider.z)).sqrMagnitude < radius * radius) return true;
                        }
                        else if (-p.x >= collider.minx - .04f && -p.x <= collider.maxx + .04f &&
                                  p.y >= collider.minz - .04f && p.y <= collider.maxz + .04f) return true;
                    }
                foreach (var plot in cultivatedCampaignPlots)
                    if (plot.Contains(p)) return true;
                return false;
            }
        }

        bool FloraSpot(Vector2 p)
        {
            string biome = BiomeAt(p);
            return (biome == "meadow" || biome == "forest") && Walk(p) && !CampaignReserved(p)
                && !InTavernYard(L3(p)) && CampaignShore(p) < -.45f && !PassageNearby(p);
        }

        float RoadVerge(Vector2 p)
        {
            if (RoadEdge(.29f)) return 1f;
            if (RoadEdge(.58f)) return .38f;
            return 0;

            bool RoadEdge(float reach) =>
                IsVerge(p + Vector2.right * reach) || IsVerge(p - Vector2.right * reach) ||
                IsVerge(p + Vector2.up * reach) || IsVerge(p - Vector2.up * reach);

            bool IsVerge(Vector2 at)
            {
                string biome = CampaignRenderBiome(at);
                return biome == "meadow" || biome == "forest" || biome == "sand";
            }
        }

        bool TryBankPosition(Vector2 center,out Vector2 bank)
        {
            bank = center;
            float best = float.MaxValue;
            for (float z = -3f; z <= 3f; z += .5f)
            for (float x = -3f; x <= 3f; x += .5f)
            {
                float distance = x*x+z*z;
                if (distance >= best) continue;
                var p = center + new Vector2(x,z);
                float edge = CampaignShore(p);
                if (edge < -.85f || edge > .40f || !Walk(p) || BiomeAt(p) == "bridge" || CampaignReserved(p)) continue;
                bank = p;
                best = distance;
            }
            return best < float.MaxValue;
        }

        void PlaceBankReed(Mats mats, Vector2 p)
        {
            var reed = NatureLib.Place("reed",mats,root.transform,MeadowPoint(p),Rr(0,360),Rr(.87f,1.43f),null,false);
            RegisterSway(reed,14f);
        }

        void PlaceCampaignLandmarks(Mats mats)
        {
            string[] structures = region.StartsWith("lake") ? new[] { "stable", "watchtower" }
                : region.StartsWith("forest") ? new[] { "watchtower", "house4" }
                : region.StartsWith("holupa") || region == "orc_village" ? new[] { "market1", "well" }
                : new[] { "stable", "watchtower" };
            foreach (var kind in structures)
            {
                for (int attempt = 0; attempt < 150; attempt++)
                {
                    var p = new Vector2(Rr(gx0,gx0+gw*CELL),Rr(gy0,gy0+gh*CELL));
                    if (!Free(p,2f) || PassageNearby(p) || (TileBiomeAt(p) == "road") || InTavernYard(L3(p))) continue;
                    var size = NatureLib.Size(kind);
                    var half = new Vector2(size.x,size.z)*.43f;
                    var r = new Rect(p-half,2f*half);
                    bool available = true;
                    for (int z = -1; z <= 1 && available; z++)
                    for (int x = -1; x <= 1; x++)
                    {
                        var q = p+new Vector2(x*half.x,z*half.y);
                        var biome = BiomeAt(q);
                        if (!Walk(q) || biome == "bridge" || biome == "road" || CampaignReserved(q) || CampaignShore(q) > -1.65f ||
                            Mathf.Abs(Relief(q)-Relief(p)) > .38f)
                        { available = false; break; }
                    }
                    if (!available) continue;
                    PlaceCampaignModel(mats,kind,r,0);
                    mapDecorationFootprints.Add(r);
                    var seat = p+new Vector2(half.x+.66f,0);
                    if (FloraSpot(seat))
                    {
                        NatureLib.Place("bench",mats,root.transform,MeadowPoint(seat),90,.85f);
                        NatureLib.Place("crate",mats,root.transform,MeadowPoint(seat+Vector2.up*.66f),12,.76f);
                    }
                    break;
                }
            }
        }

        readonly List<Rect> mapDecorationFootprints = new List<Rect>();

        bool PassageNearby(Vector2 point)
        {
            foreach (var passage in passages)
                if ((point - passage.P(region)).sqrMagnitude < 12f) return true;
            return false;
        }

        void FenceCampaignPen(Mats mats, Rect rect)
        {
            void Side(Vector2 a, Vector2 b)
            {
                var d = b - a;
                int count = Mathf.Max(1, Mathf.RoundToInt(d.magnitude / 1.9f));
                for (int i = 0; i < count; i++)
                {
                    var at = Vector2.Lerp(a,b,(i + .5f) / count);
                    NatureLib.Place("fence", mats, root.transform, MeadowPoint(at),
                        Mathf.Atan2(d.y,d.x) * Mathf.Rad2Deg, d.magnitude / (count * 1.9f));
                }
                AddCampaignCollider(Rect.MinMaxRect(Mathf.Min(a.x,b.x)-.13f, Mathf.Min(a.y,b.y)-.13f,
                    Mathf.Max(a.x,b.x)+.13f, Mathf.Max(a.y,b.y)+.13f));
            }

            var nw = rect.min;
            var ne = new Vector2(rect.xMax,rect.yMin);
            var sw = new Vector2(rect.xMin,rect.yMax);
            var se = rect.max;
            Side(nw,new Vector2(rect.center.x - .8f,rect.yMin));
            Side(new Vector2(rect.center.x + .8f,rect.yMin),ne);
            Side(sw,se);
            Side(nw,sw);
            Side(ne,se);
        }

        void PlaceCampaignModel(Mats mats, string kind, Rect rect, float yaw)
        {
            bool building = CampaignBuilding(kind);
            var size = NatureLib.Size(kind);
            float scale = Mathf.Min(rect.width / Mathf.Max(.1f,size.x), rect.height / Mathf.Max(.1f,size.z));
            var holder = NatureLib.Place(kind, mats, root.transform, MeadowPoint(rect.center), yaw,
                Mathf.Max(.15f,scale), building ? (System.Func<string,Material>)(key => NatureLib.SeeThrough(mats[key])) : null);
            if (building)
            {
                var dimensions = Mathf.Abs(yaw) % 180 > 45
                    ? new Vector2(rect.height, rect.width) : rect.size;
                float modelScale = Mathf.Round(Mathf.Max(.15f, scale) * 20f) / 20f;
                holder.transform.localScale = new Vector3(dimensions.x / Mathf.Max(.1f, size.x * modelScale), 1,
                    dimensions.y / Mathf.Max(.1f, size.z * modelScale));
                if (NatureLib.BuildingBase(kind, out var footprint))
                {
                    var min = Vector3.one * float.MaxValue;
                    var max = -min;
                    var transform = holder.transform;
                    for (int z = 0; z < 2; z++)
                    for (int x = 0; x < 2; x++)
                    {
                        var local = new Vector3(x == 0 ? footprint.min.x : footprint.max.x, 0,
                            z == 0 ? footprint.min.z : footprint.max.z) * modelScale;
                        var edge = transform.localPosition + transform.localRotation * Vector3.Scale(local, transform.localScale);
                        min = Vector3.Min(min, edge);
                        max = Vector3.Max(max, edge);
                    }
                    colliders.Add(Collider2.Box(min.x, max.x, min.z, max.z));
                }
                else AddCampaignCollider(rect);
                var at = holder.transform.localPosition;
                occluders.Add(new Vector4(at.x,at.z,Mathf.Max(rect.width,rect.height)*.48f,size.y*scale));
            }
            else if (kind == "well" || kind == "hay" || kind.StartsWith("rock") || kind.StartsWith("mrock") ||
                kind.StartsWith("oak") || kind.StartsWith("pine") || kind.StartsWith("birch"))
            {
                var p = L3(rect.center);
                float factor = kind.StartsWith("oak") || kind.StartsWith("pine") || kind.StartsWith("birch") ? .21f : .45f;
                colliders.Add(Collider2.Circle(p.x,p.z,Mathf.Min(rect.width, rect.height)*factor));
            }
        }

        void AddCampaignCollider(Rect r)
        {
            colliders.Add(Collider2.Box(-r.xMax,-r.xMin,r.yMin,r.yMax));
        }

        static void CampaignBox(Mats mats, Transform parent, string name, string material, Vector3 position, Vector3 size)
        {
            MeshGen.Obj(MeshGen.Box(size.x,size.y,size.z), mats[material], parent, position,
                Quaternion.identity, true, name);
        }

        void PlaceCampaignFurniture(Mats mats, StoryMap.LayoutProp prop)
        {
            var r = prop.rect;
            var at = MeadowPoint(r.center);
            var holder = new GameObject(prop.kind).transform;
            holder.SetParent(root.transform, false);
            holder.localPosition = at;
            holder.localRotation = Quaternion.Euler(0,prop.yaw,0);
            float w = r.width, d = r.height;
            void Box(string mat, float x, float y, float z, float sx, float sy, float sz) =>
                CampaignBox(mats,holder,prop.kind,mat,new Vector3(x,y,z),new Vector3(sx,sy,sz));
            void Surface(string mat, float y, float thickness) => Box(mat,0,y,0,w,thickness,d);
            bool blocks = true;
            switch (prop.kind)
            {
                case "table": case "bench_seat": case "pool_table":
                    float height = prop.kind == "bench_seat" ? .42f : .75f;
                    Surface("WOOD", height, .1f);
                    for (int x = -1; x <= 1; x += 2)
                    for (int z = -1; z <= 1; z += 2)
                        Box("BEAM", x * w * .38f, height * .47f, z * d * .38f, .1f,height *.94f,.1f);
                    if (prop.kind == "pool_table")
                    {
                        Box("MOSS",0,height+.055f,0,w*.87f,.035f,d*.86f);
                        foreach (float side in new[] {-1f, 1f})
                        {
                            Box("BEAM",side*w*.47f,height+.075f,0,w*.06f,.06f,d);
                            Box("BEAM",0,height+.075f,side*d*.47f,w,.06f,d*.06f);
                        }
                    }
                    break;
                case "screen":
                    Box("BEAM",0,1.3f,0,w,1.44f,Mathf.Max(.08f,d));
                    Box("LINEN",0,1.31f,-d*.5f,w*.9f,1.24f,.024f);
                    blocks = false;
                    break;
                case "projector":
                    Surface("WOOD",.37f,.74f);
                    Box("DARK",0,.89f,0,w*.65f,.27f,d*.61f);
                    break;
                case "bed":
                    Surface("WOOD",.28f,.22f);
                    Surface("LINEN",.43f,.16f);
                    if (w >= d) Box("LINEN",w*.32f,.54f,0,w*.24f,.13f,d*.77f);
                    else Box("LINEN",0,.54f,-d*.32f,w*.77f,.13f,d*.24f);
                    break;
                case "shelf":
                    Surface("WOOD",.34f,.09f); Surface("WOOD",.81f,.09f); Surface("WOOD",1.3f,.09f);
                    Box("BEAM",w/2, .7f,0,.08f,1.4f,d); Box("BEAM",-w/2,.7f,0,.08f,1.4f,d);
                    for (int i = 0; i < 4; i++)
                        Box("DARK",(i-1.5f)*w/5,.96f,0,.11f,.21f,Mathf.Min(.18f,d*.6f));
                    break;
                case "bar":
                    Surface("WOOD",.49f,.95f); Surface("BEAM",.98f,.12f);
                    break;
                case "stove": case "hearth":
                    Surface("ROCK",.25f,.5f); Surface("WETROCK",.57f,.14f);
                    CampaignLamp(holder,new Vector3(0,.62f,0),true);
                    break;
                case "ward_totem":
                    campaignWard = r.center;
                    goto case "totem";
                case "totem":
                    Box("ROCK",0,.18f,0,w,.36f,d);
                    Box("BEAM",0,1.78f,0,w*.5f,2.85f,d*.5f);
                    Box("RED",0,2.34f,0,w*.66f,.28f,d*.6f);
                    Box("LINEN",0,2.81f,0,w*.72f,.24f,d*.69f);
                    NatureLib.Place("skull", mats, holder, new Vector3(0,3.2f,0),0,1.7f);
                    break;
                case "shore_lantern":
                    Box("ROCK",0,.1f,0,w,.2f,d);
                    Box("BEAM",0,1.15f,0,.14f,2.1f,.14f);
                    Box("STEEL",0,2.22f,0,.39f,.08f,.39f);
                    CampaignLamp(holder,new Vector3(0,2.1f,0),true);
                    blocks = false;
                    break;
                case "waystone":
                    MeshGen.Obj(Cave.CaveMesh("stone",new Vector3(w,.5f,d),false),mats["WETROCK"],
                        holder,new Vector3(0,.16f,0),Quaternion.Euler(0,26,0),true,"Waystone");
                    blocks = false;
                    break;
                case "boat":
                    Surface("WOOD",.17f,.25f);
                    Box("BEAM",0,.36f,d*.42f,w,.38f,.12f);
                    Box("BEAM",0,.36f,-d*.42f,w,.38f,.12f);
                    Box("WOOD",0,.4f,0,.17f,.08f,d);
                    blocks = false;
                    break;
                case "burrow":
                    Surface("DARK",.018f,.026f);
                    blocks = false;
                    break;
                case "altar":
                    Surface("ROCK",.35f,.7f); Surface("WETROCK",.77f,.15f);
                    CampaignLamp(holder,new Vector3(w*.39f,.9f,0),true);
                    break;
                case "anvil":
                    Box("WOOD",0,.25f,0,w*.6f,.5f,d*.63f); Surface("STEEL",.59f,.16f);
                    break;
                case "spear_rack": case "grate":
                    for (int i = 0; i < 6; i++)
                        Box("STEEL",(i-2.5f)*w*.16f,.74f,0,.058f,1.42f,Mathf.Min(.10f,d));
                    Surface("BEAM",.14f,.22f);
                    break;
                case "stairs":
                    for (int i = 0; i < 6; i++)
                        Box("WOOD",0,(i+1)*.025f,(i-2.5f)*d/6,w,(i+1)*.05f,d/6);
                    blocks = false;
                    break;
                case "rug":
                    Surface("LINEN",.021f,.02f);
                    blocks = false;
                    break;
                default:
                    Surface("BEAM",.04f,.08f);
                    blocks = false;
                    break;
            }
            if (blocks) AddCampaignCollider(r);
            if (map.interior && prop.kind == "bar") CampaignLamp(holder,new Vector3(0,1.3f,0),false);
        }

        static void CampaignLamp(Transform parent, Vector3 at, bool fire)
        {
            var node = new GameObject("Lamp").transform;
            node.SetParent(parent,false);
            node.localPosition = at;
            var light = node.gameObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f,.65f,.38f);
            light.range = 4;
            light.intensity = .75f;
            light.shadows = LightShadows.None;
            if (fire)
                GlyphLayer.MakeFire(node,Vector3.zero,.034f,.036f,.16f,.04f,12,.58f);
        }

        internal void PlaceCampaignCorpse(Mats mats, Vector2 at, bool rat)
        {
            var body = MeshGen.Obj(Cave.CaveMesh(rat ? "anat_curl" : "anat_lie",
                    Vector3.one * (rat ? .82f : 1f)), mats[rat ? "BONE" : "STEEL"],
                root.transform, MeadowPoint(at), Quaternion.Euler(0,Rr(0,360),0), false, "Battlefield remains");
            GlyphLayer.Build(body);
        }
    }
}
