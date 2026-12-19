using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Packet = AsciiHero.LanTransport.Message;

namespace AsciiHero
{
    public partial class Game
    {
        void LanShareCampaign(SaveData save)
        {
            if (save == null) return;
            lanCampaign=save;
            if (save.storyDone!=null) sDone.UnionWith(save.storyDone);
            if (save.storyFlags!=null) { sFlags.Clear(); sFlags.UnionWith(save.storyFlags); }
            if (save.clock>0) gameClock=save.clock;
            sFlags.Remove(YorickTravelPending);
            sHasSkull=save.skull;
            if (sHasSkull && skullGo!=null) skullGo.SetActive(false);
        }

        LanArea LanCaptureArea()
        {
            var area=(StoryLocation)loc;
            return new LanArea { region=area.region,
                enemies=foes.Where(f=>f.L==area && !f.grabber).Select(f=>new LanEnemy
                {
                    id=f.id,x=f.p.x,z=f.p.z,heading=f.act.heading,hp=f.hp,moving=f.act.Velocity.sqrMagnitude>.08f,
                    cut=f.act.Attacking,guard=f.act.guardHeld,effects=f.effects.Encode()
                }).ToArray(),
                residents=folk.Where(f=>f.L==area).Select(f=>new LanEnemy
                { id=f.id,x=f.p.x,z=f.p.z,heading=f.act.heading,moving=f.act.Velocity.sqrMagnitude>.08f }).ToArray(),
                opened=chests.Where(c=>c.L==area && c.open).Select(c=>c.id).ToArray(),
                piles=area.piles.Select(p=>Enumerable.Range(0,p.items.Length).Sum(i=>p.items[i]!=null ? 1<<i : 0)).ToArray() };
        }

        void LanFlushArea()
        {
            if (lan==null || LanRegion==null || !LanSimulatesArea) return;
            var state=LanCaptureArea();
            if (lanHost) LanReceiveArea(lanId,state);
            else lan.Send(1,new Packet { kind="area",region=state.region,text=JsonUtility.ToJson(state) });
        }

        void LanReceiveArea(string sender,LanArea state)
        {
            if (state?.region==null || !lanOwners.TryGetValue(state.region,out var owner) || owner!=sender ||
                !lanPoses.TryGetValue(sender,out var pose) || pose.region!=state.region ||
                state.enemies==null || state.enemies.Length>1600 || state.opened==null || state.opened.Length>1600) return;
            lanAreas[state.region]=state;
            LanSendToRoom(state.region,new Packet { kind="area",region=state.region,text=JsonUtility.ToJson(state) },
                lanMembers.Values.FirstOrDefault(m=>m.id==sender)?.peer ?? 0);
            if (sender!=lanId) LanApplyArea(state);
        }

        void LanApplyArea(LanArea state)
        {
            if (state.region!=LanRegion || state.opened==null || state.enemies==null) return;
            var area=(StoryLocation)loc;
            if (state.piles!=null && state.piles.Length==area.piles.Count)
                for (int i=0;i<state.piles.Length;i++)
                    for (int limb=0;limb<area.piles[i].items.Length;limb++)
                        if ((state.piles[i] & (1<<limb))==0) area.piles[i].RemoveTaken(limb);
            var open=new HashSet<string>(state.opened);
            savedOpenChests.UnionWith(open);
            foreach (var c in chests)
                if (c.L==area && open.Contains(c.id))
                {
                    c.open=true;
                    if (c.lid==null) c.go.SetActive(false);
                }
            var byId=new Dictionary<string,LanEnemy>();
            foreach (var f in state.enemies)
                if (f?.id!=null) byId[f.id]=f;
            foreach (var f in foes)
            {
                if (f.L!=area || !byId.TryGetValue(f.id,out var remote) || !LanFinite(remote.x) ||
                    !LanFinite(remote.z) || !LanFinite(remote.heading)) continue;
                bool wasDead=f.Dead;
                f.hp=Mathf.Clamp(remote.hp,0,f.maxHp);
                bool wasHeld=f.effects.Held;
                f.effects=f.Dead?default:SpellAffliction.Decode(remote.effects);
                if(!wasHeld && f.effects.Held) InterruptFoe(f);
                f.act.gearWalk=f.act.gearRun=f.effects.Speed;
                if (f.Dead)
                {
                    savedDeadFoes.Add(f.id);
                    if (!wasDead) Die(f);
                }
                f.p=area.OnGround(remote.x,remote.z);
                f.act.heading=remote.heading;
                f.act.guardHeld=!f.effects.Held && remote.guard;
                f.ch.go.SetActive((f.p-pos).sqrMagnitude<35*35);
                if (!f.Dead && !f.effects.Held && remote.cut && !f.act.Attacking) f.act.StartAttack();
                if (remote.moving && !f.effects.Held && !f.Dead && !LanSimulatesArea)
                    f.act.Locomotion(.18f,new Vector2(Mathf.Sin(remote.heading),Mathf.Cos(remote.heading)),1,
                        null,new Vector2(f.p.x,f.p.z),null);
            }
            if (state.residents==null) return;
            byId.Clear();
            foreach (var remote in state.residents)
                if (remote?.id!=null) byId[remote.id]=remote;
            foreach (var resident in folk)
            {
                if (resident.L!=area || !byId.TryGetValue(resident.id,out var remote) || !LanFinite(remote.x) ||
                    !LanFinite(remote.z) || !LanFinite(remote.heading)) continue;
                resident.p=area.OnGround(remote.x,remote.z);
                resident.act.heading=remote.heading;
                resident.act.Locomotion(.18f,remote.moving ?
                    new Vector2(Mathf.Sin(remote.heading),Mathf.Cos(remote.heading)) : (Vector2?)null,
                    remote.moving ? .73f : 0,null,new Vector2(resident.p.x,resident.p.z),null);
            }
        }

        void LanDrawArea(float dt)
        {
            var area=(StoryLocation)loc;
            foreach (var f in foes)
            {
                if (f.L!=area || f.gone || !f.ch.go.activeSelf) continue;
                if (f.Dead) { DeadPose(f,dt); continue; }
                f.ch.go.transform.position=Vector3.Lerp(f.ch.go.transform.position,f.p,1-Mathf.Exp(-dt*13));
                f.ch.go.transform.rotation=Quaternion.RotateTowards(f.ch.go.transform.rotation,
                    Quaternion.Euler(0,f.act.heading*Mathf.Rad2Deg,0),dt*540);
                f.act.Animate(tNow,dt);
            }
            foreach (var resident in folk)
            {
                if (resident.L!=area) continue;
                var tr=resident.ch.go.transform;
                tr.position=Vector3.Lerp(tr.position,resident.p,1-Mathf.Exp(-dt*13));
                tr.rotation=Quaternion.RotateTowards(tr.rotation,Quaternion.Euler(0,resident.act.heading*Mathf.Rad2Deg,0),dt*540);
                resident.act.Animate(tNow,dt);
            }
        }

        void LanDrawPlayers(float dt)
        {
            foreach (var key in lanAvatars.Keys.ToArray())
            {
                if (lanPoses.TryGetValue(key,out var pose) && pose.region==LanRegion) continue;
                LanRemoveAvatar(lanAvatars[key]);
                lanAvatars.Remove(key);
            }
            foreach (var p in lanPoses.Values)
            {
                if (p.id==lanId || p.region!=LanRegion) continue;
                Vector3 target=new Vector3(p.x,p.y,p.z);
                if ((target-pos).sqrMagnitude>40*40 && !lanAvatars.ContainsKey(p.id)) continue;
                if (!lanAvatars.TryGetValue(p.id,out var actor))
                {
                    var model=Character.Build(new CharConfig { sex=p.text=="f" ? 'f' : 'm', shadow=true },mats,"LAN "+p.id);
                    model.glyphs=GlyphLayer.Build(model.go,Character.LimbOfBone(),false);
                    model.go.transform.position=target;
                    actor=new LanAvatar { hero=model,motion=new MotionActor(model) };
                    lanAvatars.Add(p.id,actor);
                }
                if(actor.outfit!=p.outfit)
                {
                    actor.outfit=p.outfit;
                    actor.aura=ArmourBook.Decode(p.outfit);
                    FitOutfit(actor.hero,actor.aura);
                    actor.armour=-1;
                }
                if (actor.armour != p.armour)
                {
                    actor.armour = p.armour;
                    actor.motion.SetLimbs(ArmorTestLimbs(p.armour));
                    for(int i=0;i<5;i++)
                        if(actor.hero.dressed[i]!=null) actor.hero.dressed[i].SetActive(actor.motion.limbs[i]);
                }
                var transform=actor.hero.go.transform;
                bool visible=p.number>0 && (target-pos).sqrMagnitude<45*45;
                actor.hero.go.SetActive(visible);
                if (!visible)
                {
                    if (actor.mount!=null && p.mount==0)
                    {
                        actor.area.ReleaseMount(actor.mount);
                        actor.mount=null;
                        actor.motion.Mounted=false;
                    }
                    continue;
                }
                if (actor.mount!=null) transform.position=actor.mount.rig.root.position;
                var difference=target-transform.position;
                var direction=new Vector2(difference.x,difference.z);
                if (difference.sqrMagnitude>12) transform.position=target;
                else transform.position=Vector3.Lerp(transform.position,target,1-Mathf.Exp(-dt*13));
                actor.area=(StoryLocation)loc;
                var mount=actor.area.LanMount(p.mount);
                if (mount==campaignMount) mount=null;
                if (actor.mount!=mount)
                {
                    if (actor.mount!=null) actor.area.ReleaseMount(actor.mount);
                    actor.mount=mount;
                    actor.motion.Mounted=mount!=null;
                    if (mount!=null) mount.ridden=true;
                }
                actor.motion.heading=p.heading;
                actor.motion.Locomotion(dt,mount==null && direction.sqrMagnitude>.009f ? (Vector2?)direction.normalized : null,
                    Mathf.Clamp(direction.magnitude*5f,.5f,2),null,new Vector2(transform.position.x,transform.position.z),null);
                transform.rotation=Quaternion.RotateTowards(transform.rotation,Quaternion.Euler(0,p.heading*Mathf.Rad2Deg,0),dt*650);
                actor.motion.SetFlourish(mount==null && p.flourish>0 && p.flourish<=Defence.Duration ?
                    Mathf.Clamp(actor.motion.flourishTime+dt,p.flourish,p.flourish+.13f) : 0);
                if (p.flag && !actor.motion.Attacking) actor.motion.StartAttack();
                actor.motion.Animate(tNow,dt);
                if (mount!=null)
                {
                    Vector3 feet=actor.area.OnGround(transform.position.x,transform.position.z);
                    actor.area.Ride(mount,feet,p.heading,p.pace,dt,tNow,0,0);
                    var pelvis=actor.hero.human.Bone("root");
                    if (pelvis!=null)
                    {
                        bool horse=mount.model=="riding-horse";
                        var saddle=mount.rig.CampaignRidePoint(new Vector3(0,horse ? 1.28f : .91f,-.10f));
                        var animal=mount.rig.root;
                        transform.position+=saddle-pelvis.position;
                        for (int i=0;i<2;i++)
                        {
                            string side=i==0 ? "L" : "R";
                            float sign=i==0 ? -1 : 1;
                            var thigh=actor.hero.human.Bone("upperleg01."+side);
                            var shin=actor.hero.human.Bone("lowerleg01."+side);
                            var foot=actor.hero.human.Bone("foot."+side);
                            if (thigh==null || shin==null || foot==null) continue;
                            LegIK(thigh,shin,foot,saddle+animal.right*sign*.35f+animal.forward*.14f-Vector3.up*.46f,
                                animal.forward+animal.right*sign*.7f);
                            actor.motion.PlaceHands(side,saddle+animal.right*sign*.18f+actor.hero.go.transform.forward*.49f+Vector3.up*.34f,
                                Vector3.zero,1-actor.motion.RidingArmFreedom,false);
                        }
                    }
                }
                LanDrawRemoteRod(actor,p.activity);
            }
        }

        void LanClearAvatars()
        {
            foreach (var avatar in lanAvatars.Values) LanRemoveAvatar(avatar);
            lanAvatars.Clear();
        }

        void LanRemoveAvatar(LanAvatar avatar)
        {
            if (avatar.mount!=null) avatar.area.ReleaseMount(avatar.mount);
            Destroy(avatar.hero.go);
        }

        void LanDrawRemoteRod(LanAvatar actor,int activity)
        {
            bool fishing=activity>=(int)FishingPhase.ToEdge && activity<=(int)FishingPhase.Result;
            if (fishing && actor.rod==null)
            {
                actor.rod=FishingAssets.Rod(mats,actor.hero.go.transform);
                if (actor.rod!=null) GlyphLayer.Build(actor.rod.gameObject,trackPairs:false);
            }
            if (actor.rod!=null) actor.rod.gameObject.SetActive(fishing);
            if (actor.hero.weapon!=null) actor.hero.weapon.gameObject.SetActive(!fishing);
            if (!fishing || actor.rod==null) return;
            var h=actor.hero.human;
            var hand=h.Bone("wrist.R"); var shoulder=h.Bone("upperarm01.R");
            if (hand==null || shoulder==null) return;
            var forward=actor.hero.go.transform.forward;
            float lift=activity==(int)FishingPhase.Charge ? .48f : activity==(int)FishingPhase.Cast ? .20f : 0;
            actor.motion.PlaceHands("R",shoulder.position+forward*.42f+Vector3.up*(lift-.20f),Vector3.zero,1,false);
            actor.rod.position=hand.position;
            actor.rod.rotation=Quaternion.LookRotation(forward+Vector3.up*(.20f+lift*2));
        }

        void LanRouteAction(Packet message)
        {
            if (!lanOwners.TryGetValue(message.region,out var owner)) return;
            if (owner==lanId) { LanHandleAction(message); return; }
            var target=lanMembers.Values.FirstOrDefault(m=>m.id==owner);
            if (target!=null) lan.Send(target.peer,message);
        }

        void LanSendAction(string kind,string key,int number=0)
        {
            if (lan==null || LanRegion==null) return;
            var packet=new Packet { kind=kind,id=lanId,region=LanRegion,text=key,number=number };
            if (lanHost) LanRouteAction(packet); else lan.Send(1,packet);
        }

        void LanHandleAction(Packet p)
        {
            if (p.region!=LanRegion || !LanSimulatesArea || string.IsNullOrEmpty(p.text) ||
                !lanPoses.TryGetValue(p.id,out var attacker) || attacker.region!=p.region || attacker.number<=0) return;
            var at=new Vector3(attacker.x,attacker.y,attacker.z);
            if (p.kind=="strike")
            {
                var f=foes.FirstOrDefault(candidate=>candidate.L==loc && candidate.id==p.text && !candidate.Dead && !candidate.grabber);
                if (f==null || (f.p-at).sqrMagnitude>12.25f || !f.L.SightW(at,f.p)) return;
                HitStoryFoe(f,at,Mathf.Clamp(p.number,4,20));
                LanFlushArea();
                return;
            }
            string reward;
            if (p.kind=="pile")
            {
                var claim=p.text.Split(':');
                if((claim.Length==1 && !OriginalTest) || claim.Length>2 || (claim.Length==2 && (OriginalTest || claim[1]!="wear" && claim[1]!="bag"))) return;
                if (!int.TryParse(claim[0],out var index) || index<0 || index>=loc.piles.Count || p.number<0 || p.number>=loc.piles[index].items.Length) return;
                var pile=loc.piles[index];
                if (pile.locked || loc is StoryLocation room && !room.SightW(at,pile.pos+loc.origin) ||
                    (pile.pos+loc.origin-at).sqrMagnitude>2.65f || !pile.Take(p.number)) return;
                reward=claim.Length==1?"@limb:"+p.number:"@gear:"+pile.culture+":"+p.number+":"+claim[1];
            }
            else
            {
                var chest=chests.FirstOrDefault(c=>c.L==loc && c.id==p.text);
                if (chest==null || chest.open || (chest.p-at).sqrMagnitude>3.1f || !chest.L.SightW(at,chest.p)) return;
                reward=OpenStoryChest(chest,false);
            }
            var result=new Packet { kind="reward",id=p.id,region=p.region,text=reward };
            LanFlushArea();
            if (lanHost) LanForwardReward(result);
            else lan.Send(1,new Packet { kind="reward",region=p.region,text=JsonUtility.ToJson(result) });
        }

        void LanForwardReward(Packet p)
        {
            if (p.id==lanId) { LanReward(p); return; }
            if (!lanPoses.TryGetValue(p.id,out var recipient) || recipient.region!=p.region) return;
            var target=lanMembers.Values.FirstOrDefault(m=>m.id==p.id);
            p.token=System.Guid.NewGuid().ToString("N");
            if (!lanWorld.armorTest && p.text!="@drain")
            {
                var record=LanGuestRecord(p.id);
                record.rewards=record.rewards ?? new List<Packet>();
                record.rewards.Add(p);
                LanSave();
            }
            if (target!=null) lan.Send(target.peer,p);
        }

        void LanReward(Packet p,bool replay=false)
        {
            if ((!replay && p.region!=LanRegion) || LanRegion==null || string.IsNullOrEmpty(p.text)) return;
            if (p.token!=null && !lanReceipts.Add(p.token)) return;
            if (p.text=="@restore") RestoreBody();
            else if(p.text=="@drain") { if(p.region==LanRegion) Repair(Mathf.Clamp(p.number,0,100)); }
            else if(p.text.StartsWith("@gear:",System.StringComparison.Ordinal))
            {
                var fields=p.text.Split(':');
                if(fields.Length!=4 || !int.TryParse(fields[1],out int type) || !int.TryParse(fields[2],out int slot)) return;
                var item=new Relic(type,slot);
                if(!item.Valid) return;
                ReceiveGear(item,fields[3]=="wear");
            }
            else if (p.text.StartsWith("@limb:",System.StringComparison.Ordinal))
            {
                if (!int.TryParse(p.text.Substring(6),out int limb) || limb<0 || limb>=5 || limbs[limb]) return;
                integrity.RestorePiece(limb,true); player.SetLimbs(limbs); HpFromLimbs();
                ShowToast("Подобрано: "+Character.LIMB_NAME[limb]);
            }
            else
            {
                if (p.text=="Записка о Большой Крысе" && cfg.weapon=="none") SetWeapon("sword");
                inventory.Add(p.text);
                ShowToast("Подобрано: "+p.text);
            }
            if (!lanHost) LanSaveGuest(); else LanSave();
        }

        void LanRemotePvP()
        {
            if (lan==null || !lanPvp) return;
            if (!player.Cutting) { lanSentHits.Clear(); return; }
            var forward=new Vector2(Mathf.Sin(player.heading),Mathf.Cos(player.heading));
            foreach (var p in lanPoses.Values)
            {
                if (p.id==lanId || p.region!=LanRegion || p.number<=0) continue;
                var d=new Vector2(p.x-pos.x,p.z-pos.z);
                if (d.magnitude>player.Reach || !Flanking && Vector2.Dot(forward,d.normalized)<.35f ||
                    !(loc is StoryLocation sight) || !sight.SightW(pos,new Vector3(p.x,p.y,p.z)) || !lanSentHits.Add(p.id)) continue;
                var hit=new Packet { kind="pvp",text=p.id,region=LanRegion,id=lanId };
                if (lanHost) LanPvpEvent(hit,null); else lan.Send(1,hit);
            }
        }

        void LanPvpEvent(Packet hit,LanMember attacker)
        {
            if (!lanPvp || string.IsNullOrEmpty(hit.text) || hit.id==hit.text ||
                !lanPoses.TryGetValue(hit.id,out var a) || !lanPoses.TryGetValue(hit.text,out var b) ||
                a.region!=b.region || a.region!=hit.region || a.number<=0 || b.number<=0 ||
                (new Vector2(a.x-b.x,a.z-b.z)).sqrMagnitude>8) return;
            if (attacker!=null)
            {
                if (Time.unscaledTime-attacker.hitAt<.3f) return;
                attacker.hitAt=Time.unscaledTime;
            }
            LanSendDamage(b.id,b.region,8,true,new Vector2(a.x-b.x,a.z-b.z).normalized);
        }

        Packet LanNearestEnemyTarget(Vector3 from)
        {
            if (lan==null) return null;
            Packet nearest=null;
            float best=hp>0 && respawnT<=0 ? (pos-from).sqrMagnitude : 32*32;
            foreach (var p in lanPoses.Values)
            {
                if (p.id==lanId || p.region!=LanRegion || p.number<=0) continue;
                float distance=(new Vector3(p.x,p.y,p.z)-from).sqrMagnitude;
                if (distance>=best) continue;
                best=distance; nearest=p;
            }
            return nearest;
        }

        void LanEnemyStrike(Foe f,Packet target,int damage)
        {
            if (target.dash) return;
            var toward=new Vector2(f.p.x-target.x,f.p.z-target.z).normalized;
            if (lanHost) LanSendDamage(target.id,target.region,damage,false,toward);
            else lan.Send(1,new Packet { kind="enemy_damage",region=target.region,text=target.id,number=damage,x=toward.x,z=toward.y });
        }

        // Resolve successive contacts on the defending device, even within one pose update.
        void LanReceiveHit(int damage,Vector2 toward,int hunter=0,float swing=0)
        {
            if(hp<=0 || respawnT>0 || dashT<DASH_T+.15f) return;
            if(BlockHit(toward))
            {
                Sound("block_clash",.7f,pos);
                if(hunter>0 && !lanHost) lan.Send(1,new Packet {kind="rat_block",number=hunter,pace=swing});
            }
            else Damage(damage);
        }

        void LanSendDamage(string id,string region,int damage,bool pvp,Vector2 toward,int hunter=0,float swing=0)
        {
            if (string.IsNullOrEmpty(id) || damage<1 || damage>12 || !lanPoses.TryGetValue(id,out var target) ||
                target.region!=region || target.number<=0 || target.dash) return;
            if (id==lanId) { LanReceiveHit(damage,toward); }
            else
            {
                var receiver=lanMembers.Values.FirstOrDefault(m=>m.id==id);
                if (receiver!=null) lan.Send(receiver.peer,new Packet { kind="damage",region=region,number=damage,flag=pvp,x=toward.x,z=toward.y,activity=hunter,pace=swing });
            }
        }

    }
}
