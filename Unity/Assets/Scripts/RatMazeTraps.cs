using UnityEngine;

namespace AsciiHero
{
    internal sealed partial class RatMaze
    {
        // Coordinates are local to a 4 m connector. Sideways is always local X.
        sealed class Trap
        {
            internal readonly int edge;
            internal readonly bool pit;
            readonly int id,kind,variant;
            readonly float width,delay;
            readonly Vector2 center,side,along;
            readonly Transform root,warning,mechanism;
            readonly Transform[] parts;
            readonly float[] previous;
            readonly Bounds[] shale;
            float lastTime=100;
            bool warned,launched,visible;
            static Mesh shaft,point,pebble;
            internal Trap(Transform parent,float w,int e,int index,RatMazePlan plan,Mats m,
                Material ground,Material bone,Material glow,Mesh spores)
            {
                width=w; edge=e; id=index; center=Mid(e);
                along=e%40<20?Vector2.right:Vector2.up;
                side=new Vector2(-along.y,along.x);
                kind=(plan.type[e/40]+index%5)%7;
                variant=(plan.type[e/40]-1)/5;
                pit=kind==0;
                delay=RatMazePlan.Delay(plan.level[e/40],variant);
                root=Group(parent,Vector3.zero,"Buried hazard");
                var dark=m["DARK"];
                var timber=m.Mid(m["WOOD"]);
                if(!shaft)
                {
                    shaft=MeshGen.Cylinder(.037f,.037f,.85f,7);
                    point=MeshGen.Cylinder(.094f,.005f,.23f,6);
                    pebble=MeshGen.Sphere(.05f,6,4);
                }
                for(int sign=-1;sign<=1;sign+=2) Box(root,ground,0,-.105f,sign*1.55f,w,.21f,.9f);
                warning=Group(root,Vector3.zero,"Disturbed grit");
                for(int i=0;i<8;i++)
                    MeshGen.Obj(pebble,i%3==0?bone:timber,warning,new Vector3(w*(i/8f-.45f),.015f,Mathf.Sin(i*7+index)*.8f),Quaternion.identity,false,"Dust");
                mechanism=Group(root,Vector3.zero,"Buried");
                if(pit)
                {
                    parts=new Transform[2];
                    Box(root,dark,0,-2,0,w,.1f,2.2f);
                    for(int s=0;s<2;s++)
                    {
                        float sign=2*s-1;
                        Box(root,m.Big(m["WETROCK"]),0,-1,sign*1.1f,w,2,.08f);
                        parts[s]=Group(root,Vector3.forward*(sign*1.1f),"Loose soil");
                        Box(parts[s],ground,0,-.08f,-sign*.55f,w,.16f,1.095f);
                        Box(parts[s],timber,0,-.2f,-sign*.44f,w,.09f,.13f);
                    }
                    for(int i=-1;i<=1;i+=2)
                        Prop("Jaws",mechanism,bone,new Vector3(0,-1.15f,i*.87f),1.2f,i>0?180:0);
                    for(int k=0;k<3;k++)
                        for(float x=.22f;x<w-.1f;x+=.38f)
                        {
                            var t=MeshGen.Obj(tooth,bone,mechanism,new Vector3(x-w*.5f,-.76f,(k-1)*.48f),Quaternion.Euler(0,0,7*Mathf.Sin(5*x)),false,"Fang").transform;
                            t.localScale=new Vector3(1.2f,1.45f+.3f*Mathf.Sin(x*8+k),1.2f);
                        }
                }
                else
                {
                    Box(root,ground,0,-.1f,0,w,.2f,2.2f);
                    if(kind==5 || kind==6)
                    {
                        // A buried row of bone mouths, or a staggered cave-in.
                        parts=new Transform[kind==5?4:8];
                        if(kind==6) shale=new Bounds[parts.Length];
                        for(int i=0;i<parts.Length;i++)
                        {
                            if(kind==5) parts[i]=Prop("Jaws",mechanism,bone,Vector3.zero,1,180*(i%2));
                            else
                            {
                                var rock=CaveProp(i%2==0?"boulder_a":"boulder_b");
                                shale[i]=rock.bounds;
                                parts[i]=MeshGen.Obj(rock,m["WETROCK"],mechanism,Vector3.zero,Quaternion.identity,false,"Falling shale").transform;
                            }
                        }
                    }
                    else if(kind==4)
                    {
                        for(int i=-1;i<=1;i+=2)
                            Prop("Pod",root,m["MOSS"],new Vector3(i*(w*.5f-.25f),-.22f,0),.61f,i*73);
                        parts=new Transform[18];
                        for(int n=0;n<parts.Length;n++)
                            parts[n]=MeshGen.Obj(spores,n%3==0?m["MOSS"]:glow,mechanism,Vector3.zero,Quaternion.identity,false,"Spore").transform;
                    }
                    else
                    {
                        parts=new Transform[kind==1?2:kind==2?4:1];
                        previous=new float[parts.Length];
                        for(int i=0;i<parts.Length;i++)
                        {
                            float h=Height(i), z=Lane(i);
                            float size=kind==2?.6f:.83f;
                            Prop("Idol",root,m["WETROCK"],new Vector3(-Direction(i)*(w*.5f-.02f),h-size*.28f,z),size,90*Direction(i));
                            var t=parts[i]=Group(mechanism,Vector3.zero,kind==1?"Arrow":kind==2?"Dart":"Spear");
                            var body=MeshGen.Obj(shaft,timber,t,new Vector3(0,-.425f,0),Quaternion.identity,false,"Flight").transform;
                            body.localScale=new Vector3(kind==3?1.7f:1,1,kind==3?1.7f:1);
                            MeshGen.Obj(point,bone,t,Vector3.up*.075f,Quaternion.identity,false,"Tip");
                            if(kind!=3)
                                for(int j=0;j<2;j++) Box(t,bone,0,-.75f,0,.15f,.19f,.025f).localRotation=Quaternion.Euler(0,j*90,12);
                            t.localScale=Vector3.one*(kind==2?.65f:kind==3?1.6f:1);
                        }
                    }
                }
                Hide();
            }
            float Direction(int i)=>((i+id+variant)&1)==0?1:-1;
            float Height(int i)=>.72f+(i%3)*.22f;
            float Lane(int i)=>i==0?0:(i%2==0?-1:1)*(.46f+.12f*i);

            internal void SetOpen(bool open)
            {
                if(root.gameObject.activeSelf!=open) root.gameObject.SetActive(open);
                if(!open) Hide();
            }
            internal void Hide()
            {
                if(!visible && !mechanism.gameObject.activeSelf) return;
                mechanism.gameObject.SetActive(false);
                warning.gameObject.SetActive(false);
                if(pit) foreach(var t in parts) t.localRotation=Quaternion.identity;
                visible=false; warned=launched=false; lastTime=100;
            }

            // Closest approach of two moving points in one frame, including a dash.
            static bool Swept(Vector2 p,Vector2 q,float r)
            {
                Vector2 d=q-p;
                float u=Mathf.Clamp01(-Vector2.Dot(p,d)/Mathf.Max(1e-6f,d.sqrMagnitude));
                return (p+u*d).sqrMagnitude<r*r;
            }
            internal bool Update(RatMaze run,bool host,Vector2 here,Vector2 last,System.Action<Vector2,string,float,float> sound)
            {
                float now=run.state.clock, time=now-run.state.fired[id];
                if(host && time>4.65f)
                {
                    foreach(Vector2 p in run.people)
                    {
                        var delta=p-center;
                        if(Mathf.Abs(Vector2.Dot(delta,side))>width*.5f+.12f || Mathf.Abs(Vector2.Dot(delta,along))>RatMazePlan.Trigger(kind,delay,run.sprint)) continue;
                        if(!run.area.Sight(p,center)) continue;
                        run.state.fired[id]=now; run.sendIn=0; time=0;
                        break;
                    }
                }
                if(time>delay+3.25f || time<0)
                {
                    if(visible) Hide();
                    return false;
                }
                if(time<lastTime-.3f) Hide();
                visible=true;
                bool near=(here-center).sqrMagnitude<80;
                if(!warned && near) { warned=true; sound(center,"step_gravel",.8f,.72f); }
                float a=time-delay;
                float pulse=Mathf.Clamp01(time/delay);
                warning.gameObject.SetActive(a<.3f);
                for(int i=0;i<warning.childCount;i++)
                {
                    var chip=warning.GetChild(i);
                    var v=chip.localPosition;
                    v.y=.02f+.14f*pulse*Mathf.Abs(Mathf.Sin(10*time+i*3));
                    chip.localPosition=v;
                    chip.localScale=Vector3.one*(.6f+pulse*.8f);
                }
                if(a>=0 && !launched)
                {
                    if(near) sound(center,pit || kind>=5?"hit_stone":kind==4?"cloth":"swing",.82f,pit?.61f:1.21f);
                    launched=true;
                }
                mechanism.gameObject.SetActive(a>=0);
                float x=Vector2.Dot(here-center,side),z=Vector2.Dot(here-center,along);
                float oldX=Vector2.Dot(last-center,side),oldZ=Vector2.Dot(last-center,along);
                bool hit=false;
                if(pit)
                {
                    for(int i=0;i<2;i++)
                    {
                        float t=a-i*.07f;
                        float drop=1-Mathf.Cos(Mathf.Clamp01(t/.24f)*Mathf.PI*.5f);
                        float swing=drop*91+Mathf.Sin(Mathf.Max(0,t-.24f)*22)*8*Mathf.Exp(-6*Mathf.Max(0,t-.24f));
                        float angle=(swing+2*pulse)*(1-Ease((a-2.1f)/.97f));
                        parts[i].localRotation=Quaternion.Euler((1-2*i)*angle,0,0);
                    }
                    hit=a>.17f && a<2.55f && Mathf.Abs(x)<width*.5f && (Mathf.Abs(z)<.99f || (z*oldZ<0 && Mathf.Abs(oldZ-z)<4));
                }
                else if(kind==5 || kind==6)
                {
                    for(int i=0;i<parts.Length;i++)
                    {
                        var part=parts[i];
                        float anchor=((i%4)-1.5f)*width*.25f;
                        float t=a-.036f*(i%3);
                        if(kind==5)
                        {
                            float rise=Ease(t/.16f)*(1-Ease((t-1.08f)/.5f));
                            float close=Ease((t-.12f)/.095f)*(1-Ease((t-.67f)/.29f));
                            float h=.94f-.51f*close;
                            part.localPosition=new Vector3(anchor,rise*.55f-.27f,0);
                            part.localScale=new Vector3(width*.245f,h,1.42f)*rise;
                            part.localRotation=Quaternion.Euler(19*(1-rise),180*(i%2),7*Mathf.Sin(25*t+i)*close);
                            hit|=t>.12f && t<.69f && Mathf.Abs(x-anchor)<width*.13f && Mathf.Abs(z)<.55f;
                        }
                        else
                        {
                            float u=Mathf.Clamp01((t-(i>=4?.37f:0))/.32f);
                            float rest=Mathf.Max(0,t-(i>=4?.69f:.32f));
                            float y=3*(1-u*u)+.18f+.3f*Mathf.Abs(Mathf.Sin(rest*15))*Mathf.Exp(-rest*5);
                            float lane=i>=4?.39f:-.21f;
                            var b=shale[i];
                            part.localRotation=Quaternion.Euler(89*u+i*34,97*i,140*u+35*rest);
                            part.localScale=Vector3.one*((1-Ease((rest-.48f)/.53f))*1.12f/b.size.magnitude);
                            part.localPosition=new Vector3(anchor,y,lane)-part.localRotation*Vector3.Scale(b.center,part.localScale);
                            if(u>=1 && rest<time-lastTime && near && i%4==0) sound(center,"hit_stone",.92f,.65f);
                            hit|=u>.78f && rest<.26f && Mathf.Abs(x-anchor)<.68f && Mathf.Abs(z-lane)<.8f;
                        }
                    }
                }
                else if(kind==4)
                {
                    for(int i=0;i<parts.Length;i++)
                    {
                        float t=Mathf.Clamp01((a-i*.033f)/2.15f);
                        parts[i].localPosition=new Vector3((i%6-2.5f)*width*.15f+.15f*Mathf.Sin(i+t*6),t*(1.2f+i%4*.33f),.5f*Mathf.Cos(i+t*3));
                        parts[i].localScale=Vector3.one*(1.9f*Mathf.Sin(t*Mathf.PI));
                    }
                    hit=a>.14f && a<1.84f && Mathf.Abs(z)<.93f && Mathf.Abs(x)<width*.5f;
                }
                else
                {
                    for(int i=0;i<parts.Length;i++)
                    {
                        float t=a-i*(kind==2?.095f:.22f);
                        float duration=RatMazePlan.Travel(kind);
                        float u=Mathf.Clamp01(t/duration);
                        float px=Direction(i)*width*(u-.5f);
                        if(near && t>=duration && lastTime-delay-i*(kind==2?.095f:.22f)<duration)
                            sound(center+side*px,"hit_stone",.47f,1.15f);
                        float arc=kind==2?.08f:.2f;
                        var tform=parts[i];
                        tform.gameObject.SetActive(t>=0 && t<duration+.72f);
                        tform.localPosition=new Vector3(px,Height(i)+4*arc*u*(1-u),Lane(i));
                        float vibrate=Mathf.Max(0,t-duration);
                        float tilt=Mathf.Atan2(4*arc*(1-2*u),width)*Mathf.Rad2Deg+Mathf.Sin(vibrate*41)*Mathf.Exp(-8*vibrate)*8;
                        tform.localRotation=Quaternion.Euler(0,0,Direction(i)*(tilt-90));
                        if(t>=0 && t<=duration+.07f)
                        {
                            float before=lastTime>time || t<=time-lastTime ? -Direction(i)*width*.5f:previous[i];
                            hit|=Swept(new Vector2(oldX-before,oldZ-Lane(i)),new Vector2(x-px,z-Lane(i)),kind==3?.4f:.32f);
                        }
                        previous[i]=px;
                    }
                }
                lastTime=time;
                return hit;
            }
        }
    }
}
