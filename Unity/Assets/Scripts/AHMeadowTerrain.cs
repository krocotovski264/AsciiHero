using System.Collections.Generic;
using UnityEngine;

namespace AsciiHero
{
    public partial class StoryLocation
    {
        // The same surface feeds the meshes, props, road ribbons and runtime grounding.
        float Relief(Vector2 p)
        {
            if (!outdoor) return 0;

            if (map.authoredLayout)
            {
                float elevation = map.authoredRelief * (Mathf.Sin(p.x * .21f + p.y * .1f)
                    + .45f * Mathf.Cos(p.x * .38f - p.y * .26f));
                foreach (var hill in map.layoutHills)
                    elevation += hill.w * Landform(p, new Vector2(hill.x, hill.y), hill.z, hill.z * .85f);
                if (map.authoredRelief == 0) return elevation;
                float scale = 1;
                foreach (var item in map.layoutProps)
                    if (item.kind == "pond")
                    {
                        var bounds = item.rect;
                        var offset = p - bounds.center;
                        float t = new Vector2(2 * offset.x / bounds.width, 2 * offset.y / bounds.height).magnitude;
                        float blend = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.85f,1.3f,t));
                        elevation = Mathf.Lerp(-.24f,elevation,blend);
                    }
                foreach (var passage in passages)
                    scale = Mathf.Min(scale,Mathf.SmoothStep(0,1,
                        Mathf.InverseLerp(1.5f,4f,Vector2.Distance(p,passage.P(region)))));
                return elevation * scale;
            }

            float x = p.x, z = p.y;
            float height = .87f*Mathf.Sin(x*.135f+z*.103f)
                + .52f*Mathf.Sin(z*.29f-x*.081f)
                + .20f*Mathf.Sin(x*.56f+z*.25f)*Mathf.Sin(z*.47f-x*.31f);
            height += 1.50f*Landform(p,new Vector2(-38,70),10,8);
            height += 1.32f*Landform(p,new Vector2(-19,84),9,7);
            height += .86f*Landform(p,new Vector2(-50,90),7,8);
            height -= 1.58f*Landform(p,new Vector2(-30,58),8,6);
            height -= 1.22f*Landform(p,new Vector2(-16,71),6,9);
            height -= .97f*Landform(p,new Vector2(-45,82),5,4);

            float weight = 1;
            foreach (var portal in passages)
            {
                Vector2 offset = p-portal.P(region);
                float distance = offset.magnitude;
                if (portal.Style(region) == "house")
                {
                    Vector2 normal = portal.N(region);
                    float lateral = Vector2.Dot(offset,new Vector2(normal.y,-normal.x));
                    float forward = -Vector2.Dot(offset,normal);
                    distance = TavernYard.LevelGroundDistance(lateral,forward);
                }
                weight = Mathf.Min(weight,Mathf.SmoothStep(0,1,Mathf.InverseLerp(2f,7.5f,distance)));
            }
            return height*weight;
        }

        static float Landform(Vector2 p, Vector2 center, float rx, float rz)
        {
            float x = (p.x-center.x)/rx, z = (p.y-center.y)/rz;
            float t = Mathf.Max(0,1-x*x-z*z);
            return t*t;
        }

        Vector3 MeadowPoint(Vector2 p, float offset = 0) => L3(p,Relief(p)+offset);

        public Vector3 OnGround(float x, float z) => new Vector3(x,origin.y+Relief(new Vector2(origin.x-x,z-origin.z)),z);

        // The short edges keep the rendered surface within a few centimetres of the height field.
        void ReliefTriangle(MB mesh, Vector2 a, Vector2 b, Vector2 c, int levels, float offset = 0)
        {
            if (levels == 0)
            {
                TriUp(mesh,MeadowPoint(a,offset),MeadowPoint(b,offset),MeadowPoint(c,offset));
                return;
            }
            var ab = (a+b)*.5f;
            var bc = (b+c)*.5f;
            var ca = (c+a)*.5f;
            ReliefTriangle(mesh,a,ab,ca,levels-1,offset);
            ReliefTriangle(mesh,ab,b,bc,levels-1,offset);
            ReliefTriangle(mesh,ca,bc,c,levels-1,offset);
            ReliefTriangle(mesh,ab,bc,ca,levels-1,offset);
        }

        Vector3 MeadowNormal(Vector2 p)
        {
            const float step = .12f;
            float dx = Relief(p+Vector2.right*step)-Relief(p-Vector2.right*step);
            float dz = Relief(p+Vector2.up*step)-Relief(p-Vector2.up*step);
            return new Vector3(dx,step*2,-dz).normalized;
        }

        void MeadowNormals(Mesh mesh, List<Vector3> positions)
        {
            var normals = new Vector3[positions.Count];
            for (int i = 0; i < positions.Count; i++)
                normals[i] = MeadowNormal(new Vector2(-positions[i].x,positions[i].z));
            mesh.normals = normals;
        }

        void MeadowPath(Transform parent, Material mat, Vector2[] line, float width,
            float offset, string label, Material ground = null)
        {
            var origin = parent.localPosition;
            Forest.PathStrip(parent,mat,line,width,offset+.028f,label,ground,
                (x,z) => Relief(new Vector2(-x-origin.x,z+origin.z))-origin.y);
        }
    }
}
