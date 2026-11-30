using System.Collections.Generic;
using Team5.Rebuild.Presentation.LegacyUI;
using Team5.Rebuild.Session;
using Team5.Rebuild.Simulation;
using UnityEngine;
using UnityEngine.Rendering;

namespace Team5.Rebuild.Presentation
{
    // Presentation only: cast bursts and persistent marks follow the authoritative
    // simulation clock/status values. No collider, damage, or animation asset changes.
    [DisallowMultipleComponent]
    public sealed class LegendarySkillEffects : MonoBehaviour
    {
        private static readonly Color Ice = new Color(.34f,.86f,1f,1f);
        private static readonly Color Rally = new Color(1f,.47f,.12f,1f);
        private static readonly Color Ward = new Color(.32f,.82f,1f,1f);
        private static readonly Color Gold = new Color(1f,.81f,.24f,1f);
        private sealed class Mark
        {
            public Transform Root, Shell;
            public LineRenderer Ring;
            public Transform[] Shards;
            public double Born;
        }
        private sealed class Burst
        {
            public Transform Root;
            public LineRenderer Ring;
            public double Born;
            public float Radius;
            public Color Hue;
        }
        private BattleSession session;
        private BattleSimulation sim;
        private MinionMaterials art;
        private Transform effects;
        private Material iceShell, iceShard, wardShell, ink, frostRune;
        private static MaterialPropertyBlock ringTint;
        private readonly Dictionary<int, Mark> frost = new Dictionary<int, Mark>();
        private readonly Dictionary<int, Mark> rallies = new Dictionary<int, Mark>();
        private readonly Dictionary<int, Mark> wards = new Dictionary<int, Mark>();
        private readonly List<Burst> bursts = new List<Burst>();
        private readonly HashSet<int> active = new HashSet<int>();
        private readonly List<int> remove = new List<int>();
        private const int Segments = 48;

        public void Bind(BattleSession owner)
        {
            if (session != owner) { Unbind(); session = owner; }
            if (isActiveAndEnabled) Connect();
        }
        private void OnEnable() => Connect();
        private void Connect()
        {
            if (session == null || BattleSceneFlow.IsPreviewScene(gameObject.scene)) return;
            session.SimulationCreated -= Rebind;
            session.SimulationCreated += Rebind;
            Rebind(session.Simulation);
        }
        private void Rebind(BattleSimulation next)
        {
            if (sim == next && effects != null) return;
            DetachSimulation(); Clear(); sim = next;
            if (sim == null) return;
            art = new MinionMaterials();
            effects = new GameObject("Legendary Skill Effects").transform;
            effects.SetParent(transform,false);
            iceShell = art.Glow(new Color(.50f,.84f,1f,.30f), art.Facets);
            iceShard = art.Toon(new Color(.55f,.88f,1f),.22f);
            wardShell = art.Glow(new Color(.25f,.76f,1f,.16f), art.Facets);
            ink = art.Glow(Color.white,null);
            frostRune = art.Glow(new Color(.72f,.96f,1f,.78f),art.Frost);
            sim.LegendarySkillUsed += Cast;
            sim.TowerDamaged += TowerHit;
        }
        private void Cast(UnitRole role,int member,Vector3 position)
        {
            switch(role)
            {
                case UnitRole.Captain: AddBurst(position,2.0f,Gold); break;
                case UnitRole.Frostweaver: AddBurst(position,LegendarySkillRules.FreezeRadius,Ice); break;
                case UnitRole.Warcaller: AddBurst(position,LegendarySkillRules.RallyRadius,Rally); break;
                case UnitRole.Aegis: AddBurst(position,LegendarySkillRules.BarrierRadius,Ward); break;
            }
        }
        private void TowerHit(TowerDamageEvent hit)
        {
            foreach(var unit in sim.Units)
            {
                if(unit.Id!=hit.MemberId || unit.Role!=UnitRole.Captain) continue;
                foreach(var tower in sim.Towers)
                    if(tower.Id==hit.TowerId) { AddBurst(tower.Position,1.7f,Gold); return; }
            }
        }
        private void AddBurst(Vector3 point,float radius,Color color)
        {
            if(effects==null)return;
            var root = Root("Skill activation",point);
            var line = MakeRing(root,.12f,ink);
            bursts.Add(new Burst {Root=root,Ring=line,Born=sim.ElapsedTime,Radius=radius,Hue=color});
            DrawRing(line,.2f,.18f,color);
        }
        private Transform Root(string name,Vector3 position)
        {
            var root=new GameObject(name).transform; root.SetParent(effects,false); root.position=position; return root;
        }
        private static Transform Part(Transform root,string name,Mesh mesh,Material material)
        { return MinionMaterials.Show(root,name,mesh,material).transform; }
        private static LineRenderer MakeRing(Transform root,float width,Material material)
        {
            var go=new GameObject("Status ring");go.transform.SetParent(root,false);
            var line=go.AddComponent<LineRenderer>();line.useWorldSpace=false;line.loop=true;line.positionCount=Segments;
            line.sharedMaterial=material;line.widthMultiplier=width;line.numCornerVertices=2;
            line.shadowCastingMode=ShadowCastingMode.Off;line.receiveShadows=false;line.sortingOrder=100;
            return line;
        }
        private static void DrawRing(LineRenderer line,float radius,float height,Color color)
        {
            // URP Unlit does not consistently consume line vertex tint. Set the
            // per-renderer base color too, without mutating the shared material.
            line.startColor=line.endColor=Color.white;
            if (ringTint == null) ringTint = new MaterialPropertyBlock();
            ringTint.Clear(); ringTint.SetColor("_BaseColor",color); ringTint.SetColor("_Color",color);
            line.SetPropertyBlock(ringTint);
            for(var i=0;i<Segments;i++)
            { var a=i*Mathf.PI*2/Segments;line.SetPosition(i,new Vector3(Mathf.Cos(a)*radius,height,Mathf.Sin(a)*radius)); }
        }
        private Mark IceMark(TowerState tower)
        {
            var root=Root("Frozen tower "+tower.Id,tower.Position);
            var width=Mathf.Max(1.25f,tower.Definition.Footprint.x*.8f);
            var height=1.65f;
            // Fit to the actual tower model, ignoring world-space range indicators.
            foreach(var source in session.Towers)
            {
                if(source==null || source.RuntimeState!=tower)continue;
                var found=false;var bounds=new Bounds();
                foreach(var renderer in source.GetComponentsInChildren<MeshRenderer>())
                {
                    if(!renderer.enabled || renderer.bounds.size.sqrMagnitude>36f)continue;
                    if(!found){bounds=renderer.bounds;found=true;}else bounds.Encapsulate(renderer.bounds);
                }
                if(found){width=Mathf.Clamp(Mathf.Max(bounds.size.x,bounds.size.z)*1.15f,1.15f,3.6f);
                    height=Mathf.Clamp(bounds.max.y-tower.Position.y+.2f,1.2f,4f);}
                break;
            }
            var shell=Part(root,"Translucent ice casing",art.Hex,iceShell);
            shell.localPosition=Vector3.up*height*.5f;shell.localScale=new Vector3(width,height,width);
            var snow=Part(root,"Frost rune",art.Flat,frostRune);
            snow.localPosition=Vector3.up*.11f;snow.localScale=new Vector3(width*1.7f,1,width*1.7f);
            var shards=new Transform[6];
            for(int i=0;i<shards.Length;i++)
            {
                var a=i*Mathf.PI/3;
                var shard=Part(root,"Ice crystal",art.Gem,iceShard);shards[i]=shard;
                shard.localPosition=new Vector3(Mathf.Cos(a)*width*.43f,height*.29f,Mathf.Sin(a)*width*.43f);
                shard.localRotation=Quaternion.Euler(16*Mathf.Cos(a),i*60,16*Mathf.Sin(a));
                shard.localScale=new Vector3(.20f,height*.60f,.20f);
            }
            var ring=MakeRing(root,.08f,ink);DrawRing(ring,width*.72f,.13f,Ice);
            return new Mark {Root=root,Shell=shell,Ring=ring,Shards=shards,Born=sim.ElapsedTime};
        }
        private Mark UnitMark(UnitState unit,bool barrier)
        {
            var root=Root((barrier?"Guardian ward ":"Battle cry ")+unit.Id,unit.Position);
            var ring=MakeRing(root,.065f,ink);
            Transform shell=null;
            if(barrier)
            {shell=Part(root,"Protective shell",art.Ball,wardShell);shell.localPosition=Vector3.up*.57f;shell.localScale=new Vector3(1.02f,1.28f,1.02f);}
            return new Mark{Root=root,Shell=shell,Ring=ring,Born=sim.ElapsedTime};
        }
        private void LateUpdate()
        {
            if(sim==null || effects==null)return;
            if(sim.Outcome!=BattleOutcome.Running){ClearMarks();return;}
            var now=sim.ElapsedTime;
            active.Clear();
            foreach(var tower in sim.Towers)
            {
                if(!tower.IsAlive || tower.FrozenRemaining<=0)continue;
                active.Add(tower.Id);
                if(!frost.TryGetValue(tower.Id,out var mark))frost[tower.Id]=mark=IceMark(tower);
                mark.Root.position=tower.Position;
                var age=(float)(now-mark.Born);
                var grow=Mathf.SmoothStep(.18f,1f,Mathf.Clamp01(age/.22f));
                mark.Root.localScale=Vector3.one*grow;
                mark.Ring.widthMultiplier=.075f+.025f*Mathf.Sin(age*6f);
            }
            Prune(frost);
            UpdateAllies(rallies,false,now);UpdateAllies(wards,true,now);
            for(int i=bursts.Count-1;i>=0;i--)
            {
                var b=bursts[i];var t=(float)(now-b.Born)/.70f;
                if(t>=1){Release(b.Root);bursts.RemoveAt(i);continue;}
                var c=b.Hue;c.a=1-t;
                b.Ring.widthMultiplier=Mathf.Lerp(.16f,.045f,t);
                DrawRing(b.Ring,Mathf.Lerp(.22f,b.Radius,Mathf.SmoothStep(0,1,t)),.18f,c);
            }
        }
        private void UpdateAllies(Dictionary<int,Mark> marks,bool barrier,double now)
        {
            active.Clear();
            foreach(var unit in sim.Units)
            {
                if(!unit.IsAlive || (barrier?unit.BarrierRemaining<=0 || unit.BarrierHits<=0:unit.DamageBuffRemaining<=0))continue;
                active.Add(unit.Id);
                if(!marks.TryGetValue(unit.Id,out var mark))marks[unit.Id]=mark=UnitMark(unit,barrier);
                mark.Root.position=unit.Position;
                var age=(float)(now-mark.Born);var wave=.5f+.5f*Mathf.Sin(age*7f);
                var color=barrier?Ward:Rally;color.a=.75f+.25f*wave;
                DrawRing(mark.Ring,(barrier ? .59f : .47f)+.045f*wave,.16f,color);
                if(mark.Shell!=null) mark.Shell.localScale=new Vector3(1.02f,1.28f,1.02f)*(unit.BarrierHits>=2?1f:.88f);
            }
            Prune(marks);
        }
        private void Prune(Dictionary<int,Mark> marks)
        {
            remove.Clear();foreach(var item in marks)if(!active.Contains(item.Key))remove.Add(item.Key);
            foreach(var id in remove){Release(marks[id].Root);marks.Remove(id);}
        }
        private static void Release(Transform root)
        { if(root!=null){root.gameObject.SetActive(false);Destroy(root.gameObject);} }
        private void ClearMarks()
        {
            foreach(var item in frost.Values)Release(item.Root);frost.Clear();
            foreach(var item in rallies.Values)Release(item.Root);rallies.Clear();
            foreach(var item in wards.Values)Release(item.Root);wards.Clear();
            foreach(var b in bursts)Release(b.Root);bursts.Clear();
        }
        private void Clear()
        { ClearMarks();Release(effects);effects=null;art?.Dispose();art=null; }
        private void DetachSimulation()
        { if(sim!=null){sim.LegendarySkillUsed-=Cast;sim.TowerDamaged-=TowerHit;}sim=null; }
        private void Unbind()
        { if(session!=null)session.SimulationCreated-=Rebind;DetachSimulation();Clear(); }
        private void OnDisable()=>Unbind();
        private void OnDestroy()=>Unbind();
    }
}
