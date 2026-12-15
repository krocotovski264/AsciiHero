using UnityEngine;

namespace AsciiHero
{
    public partial class Game
    {
        static Vector3 ShotPoint(float x,float y,float z)=>new Vector3(x,y,z);
        static float Beat(float t,float at,float decay)=>t<at?0:Mathf.Exp(-(t-at)*decay);
        static float Window(float t,float a,float b,float c,float d)=>Smooth(a,b,t)*(1-Smooth(c,d,t));

        // Integrate a brief time stop without reversing any particle or bone.
        static float EmberClock(float t)=>t-.96f*Mathf.Clamp(t-41.2f,0,2.1f);

        void StageFrame(Ashfall f,float t,float dt)
        {
            int set=t<12?0:t<29.6f?1:2;
            if(set!=f.set)
            {
                f.field.gameObject.SetActive(set==0);f.maze.root.gameObject.SetActive(set==1);
                f.ridge.gameObject.SetActive(set==2);f.sky.gameObject.SetActive(set!=1);
                f.set=set;
                f.motion.ResetSim();f.motion.heading=set==0?-1.57f:0;
                f.clouds.SetFloat("_Storm",set==2?1:0);
                if(set==0) SetAmbient(Mats.Hex(0x899bd1)*.72f,Mats.Hex(0x9a8162)*.62f,Mats.Hex(0x403b35));
                else if(set==1) SetAmbient(Mats.Hex(0x25445d),Mats.Hex(0x162635),Mats.Hex(0x0f1721));
                else SetAmbient(Mats.Hex(0x6974ac)*.62f,Mats.Hex(0x77414c)*.64f,Mats.Hex(0x301f2a));
            }
            float gust=Window(t,8,10.45f,11.38f,12);
            f.sun.transform.rotation=set==0?Quaternion.Euler(25,27,0):Quaternion.Euler(24,159,0);
            f.sun.color=set==1?Mats.Hex(0x7dbadf):Mats.Hex(0xffbf89);
            f.sun.intensity=set==0?1.26f-gust*.91f:set==1?.24f:1.04f;
            f.edge.intensity=set==0?.48f:set==1?.19f:.64f;
            f.edge.transform.rotation=Quaternion.Euler(21,set==0?163:16,0);
            ascii.exposure=set==1?1.6f:1.24f;
            f.clouds.SetFloat("_FilmTime",t);
            float strength=set==0?.35f+.16f*Mathf.Sin(2*t)+1.2f*gust:set==1?.22f:1.24f+.45f*Mathf.Cos(3*t);
            Shader.SetGlobalVector("_AsciiWind",new Vector4(.89f,-.46f,strength,0));
            Shader.SetGlobalVector("_AsciiWindOff",new Vector4(.56f*t,-.28f*t,0,0));
            DirectKnight(f,t,dt,strength);
            if(set==1) f.maze.Run(t,dt);
            DirectDragon(f,t);
            DirectLens(f,t);
            f.sky.position=sceneCam.transform.position;
            ascii.depthRef=Mathf.Clamp((cineAt-cineEye).magnitude,2,14);
            ascii.SetSize(Screen.width,Screen.height,Mathf.Max(4,Screen.height/189f));
            ascii.UpdateReflection();
            magicFx.Begin(sceneCam,false,false);
            FilmEffects(f,t);
            magicFx.Upload();f.previous=t;
        }

        void DirectKnight(Ashfall f,float t,float dt,float wind)
        {
            var a=f.motion;
            bool walking=t>=3.43f && t<8.57f;
            bool run=t>=15.45f && t<18.45f;
            // Cut on movement. The screen direction stays constant through the fork.
            float stride=Mathf.Clamp(t-3.43f,0,5.14f);
            var p=f.set==0?ShotPoint(7.46f-stride,0,.79f+.262f*stride):
                f.set==1?ShotPoint(0,0,-8.07f+Mathf.Clamp(t-15.45f,0,3)*2.69f):Vector3.zero;
            f.lead=p;
            if(f.previous<18.5f && t>=18.5f) a.ResetSim();
            Vector2? move=walking?new Vector2(-.967f,.253f):run?Vector2.up:(Vector2?)null;
            a.speedCap=run?2.69f:1.04f;
            a.Locomotion(dt,move,run?1.74f:1,null,new Vector2(p.x,p.z),null);
            a.PokeIdle();
            a.combatT=t>19?MotionActor.COMBAT_HOLD:0;
            a.guardHeld=t>=38.3f && t<41.15f;
            if(f.previous<24.37f && t>=24.37f) a.StartAttack(AttackDirection.LeftToRight);
            if(f.previous<45.12f && t>=45.12f) a.StartAttack(AttackDirection.Downward);
            var model=f.knight.go.transform;
            model.SetPositionAndRotation(p,Quaternion.Euler(0,f.set==0?-75+65*Smooth(8.42f,9.3f,t):0,0));
            // Slow the actor locally during the suspension. The score and camera keep time.
            float freeze=Window(t,41.19f,41.44f,43.04f,43.42f);
            float step=dt*(1-.91f*freeze);
            a.Animate(t,step);
            float cast=Mathf.Max(Window(t,20.72f,21.5f,22.94f,23.86f),Window(t,40.5f,41.19f,44.22f,45.01f));
            if(cast>0) a.PlaceHands("L",p+ShotPoint(-.26f,1.52f,.61f),Vector3.zero,cast,false);
            f.hand=f.knight.human.Bone("wrist.L").position+model.forward*.12f;
            if(f.cloth!=null)
            {
                f.cloth.Update(step,ShotPoint(.42f*wind,0,-wind));
                f.cloth.Apply(f.block,f.cape);
            }
            model.gameObject.SetActive(t<12 || t>=15.48f && t<27.61f || t>=29.6f);
            Shader.SetGlobalVector("_AsciiHeroVel",a.Velocity);
        }

        static void DirectDragon(Ashfall f,float t)
        {
            var d=f.dragon;
            d.root.gameObject.SetActive(t>=8.74f && t<12 || t>=29.6f);
            if(!d.root.gameObject.activeSelf) return;
            if(t<12)
            {
                float u=(t-8.74f)/3.26f;
                d.root.SetPositionAndRotation(ShotPoint(Mathf.Lerp(-24,17,u),14.4f-4*u,18-17*u),
                    Quaternion.Euler(5,112,-16+21*u));
                d.Pose(.27f+(t-8.74f)*.96f,0,1,0,0,0,0);
                return;
            }
            float dive=Mathf.Clamp01((t-29.6f)/4.8f);
            float flight=1-Smooth(33.33f,34.4f,t);
            float impact=Beat(t,34.4f,4.7f);
            var p=Bez(ShotPoint(-10,17,42),ShotPoint(1,15,26),ShotPoint(0,3.8f,15),ShotPoint(0,0,13.4f),dive);
            p.y+=flight*.51f*Mathf.Sin((t-30)*4);
            p.y=Mathf.Max(0,p.y);
            d.root.SetPositionAndRotation(p,Quaternion.Euler(flight*(14-29*Smooth(32,34,t)),180-17*flight,
                -18*flight*(1-dive)));
            float attack=Window(t,39.86f,40.46f,43.38f,44.27f);
            float inhale=Window(t,36.57f,38.94f,39.62f,40.39f);
            float recoil=Window(t,45.59f,46.15f,47.41f,49);
            float poseTime=EmberClock(t);
            // Downstroke above the ridge, then flare with the wings raised for landing.
            float flyTime=1.17f+Mathf.Clamp(t-29.6f,0,4.8f)*.62f;
            float idleTime=Mathf.Max(0,poseTime-33.33f)*.335f;
            d.Pose(flyTime,idleTime,flight,impact,inhale,attack,recoil);
        }

        void DirectLens(Ashfall f,float t)
        {
            Vector3 V(float x,float y,float z)=>ShotPoint(x,y,z);
            var h=f.lead;var d=f.dragon;
            float focal=38,roll=0;
            var eye=h;var at=h;
            float U(float a,float b)=>Smooth(a,b,t);
            bool pov=false;
            // 01-04. The first swing of a wing takes the sun out of the wheat.
            if(t<4.8f)
            {
                float u=U(0,5.65f);
                eye=Bez(V(2.94f,.84f,-3.15f),V(3.21f,1.19f,-4),V(4.41f,1.64f,-5.22f),V(4.11f,1.92f,-7.41f),u);
                at=Vector3.Lerp(V(3.64f,1.09f,-5.91f),V(3.33f,3.54f,-19.5f),u);
                focal=36-6*u;
            }
            else if(t<7.34f)
            {
                float u=(t-4.8f)/2.54f;
                eye=h+V(-1.44f+2*u,.49f+.54f*u,-3.42f);
                at=h+V(-.53f,1,0);focal=42-8*u;
            }
            else if(t<8.88f)
            {
                float u=U(7.25f,8.96f);
                eye=h+V(-1.76f,1.3f+.29f*u,-.83f+.31f*u);
                at=h+V(0,1.45f+.21f*u,0);focal=28-6*u;
            }
            else if(t<12)
            {
                pov=true;
                float u=U(8.88f,11.8f);
                eye=h+V(0,1.645f+.027f*Mathf.Sin(t*4),.21f);
                at=Vector3.Lerp(eye+V(-.85f,.15f,1),d.root.position+Vector3.up*2.7f,U(8.88f,9.68f));
                roll=-3+10*u;focal=58+7*u;
            }
            // 05-09. Start at the skull, slide along a fault, then break into a run.
            else if(t<15.5f)
            {
                float u=U(12,15.92f);
                eye=V(-2.87f+2.65f*u,.24f+1.12f*u,-1.12f+4.35f*u);
                at=Vector3.Lerp(V(-2.84f,.22f,.12f),V(0,1.28f,8),U(12.12f,14.12f));focal=42+7*u;
            }
            else if(t<18.5f)
            {
                pov=true;
                float cycle=(t-15.5f)*9.1f;
                eye=h+V(.058f*Mathf.Sin(cycle),1.53f+.051f*Mathf.Sin(2*cycle),.24f);
                at=eye+V(.24f*Mathf.Sin(t*3.1f),-.14f+.04f*Mathf.Cos(cycle),1.84f);
                roll=1.2f*Mathf.Sin(cycle);focal=66;
            }
            else if(t<20.95f)
            {
                float u=(t-18.5f)/2.45f;
                eye=V(.51f-.91f*u,.22f+.4f*u,9.88f-9.45f*u);
                at=eye+V(.3f*u,.48f,3.67f);roll=-5+6*u;focal=48;
            }
            else if(t<23.87f)
            {
                float u=U(20.74f,24.39f);
                eye=V(-.74f-1.07f*u,1.54f-.71f*u,-1.59f+.91f*u);
                at=V(-.06f,1.28f,1.55f+1.79f*u);focal=53-9*u;
            }
            else if(t<26.58f)
            {
                float u=U(23.75f,26.86f);
                eye=V(2.69f-.23f*u,1.01f-.53f*u,-.72f+3.65f*u);
                at=V(0,1.39f,.79f+1.54f*u);focal=52;roll=-6+9*u;
            }
            else if(t<29.6f)
            {
                float u=U(26.55f,29.3f);
                eye=V(.79f-u,.38f+1.1f*u,1.1f+2.72f*u);
                at=V(0,1.6f+2*u,4.6f);focal=46+16*u;
            }
            // 10-13. Preserve the line between the knight and the dragon.
            else if(t<32.44f)
            {
                float u=U(29.4f,32.6f);
                eye=V(-.74f-1.55f*u,.48f+1.18f*u,-2.61f-.54f*u);
                at=Vector3.Lerp(V(0,2.6f,11),d.root.position+Vector3.up*1.35f,.48f+.34f*u);
                focal=44+5*u;
            }
            else if(t<34.39f)
            {
                float u=U(32.29f,34.55f);
                eye=d.root.position+V(7.4f+3*u,1.03f,-7.38f);
                at=d.head.position+V(0,-.8f,1.17f);focal=46;roll=-9+9*u;
            }
            else if(t<37.32f)
            {
                float u=U(34.39f,37.74f);
                eye=V(2.66f+.4f*u,.17f+1.58f*u,9.54f-4.9f*u);
                at=Vector3.Lerp(V(1.12f,.42f,12.95f),d.head.position,U(34.55f,36.8f));focal=44+6*u;
            }
            else if(t<40.18f)
            {
                float u=U(37.25f,40.24f);
                eye=d.head.position+V(1.59f-.34f*u,.23f-.77f*u,-.9f-2.58f*u);
                at=Vector3.Lerp(d.Eye(-1),d.Mouth,U(38.33f,40.4f));focal=22+19*u;
            }
            // 14-17. One held breath before the return stroke.
            else if(t<42.86f)
            {
                pov=true;eye=V(.03f,1.605f,.19f);
                at=Vector3.Lerp(d.Mouth,V(-.32f,1.51f,2),U(40.72f,41.91f));focal=63-14*U(41.2f,42.86f);
            }
            else if(t<45.5f)
            {
                float u=U(42.59f,45.8f),a=-1.24f+1.48f*u;
                eye=V(3.2f*Mathf.Cos(a),1.15f-.74f*u,3.2f*Mathf.Sin(a));
                at=V(0,1.21f,1.61f-.65f*u);focal=44;roll=-3+7*u;
            }
            else if(t<46.47f)
            {
                float u=(t-45.5f)/.97f;
                eye=V(1.86f-u,.75f+1.1f*u,1.1f+5.23f*u);at=d.Mouth;focal=57-15*u;
            }
            else
            {
                float u=U(46.43f,51.25f);
                eye=V(-2.7f-1.75f*u,1.03f+.39f*u,-3.3f-4.56f*u);
                at=V(.56f,2.21f,5.4f);focal=39;
            }
            float shake=.017f*Beat(t,11.05f,4)+.034f*Beat(t,14.3f,3)+.052f*Beat(t,21.54f,5)
                +.049f*Beat(t,24.75f,7)+.096f*Beat(t,34.4f,3.3f)+.034f*Window(t,39.04f,40,41,41.27f)+.12f*Beat(t,46.43f,5);
            eye+=V(Mathf.Sin(71*t),Mathf.Cos(53*t),Mathf.Sin(47*t))*shake;
            cineEye=eye;cineAt=at;
            sceneCam.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(at-eye)*Quaternion.Euler(0,0,roll+shake*12*Mathf.Cos(65*t)));
            sceneCam.nearClipPlane=pov?.185f:.045f;
            sceneCam.fieldOfView=focal;
        }
    }
}
