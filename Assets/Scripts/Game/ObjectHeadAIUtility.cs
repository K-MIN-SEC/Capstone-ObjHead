using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Utility considerations for actions that do not deal immediate explosion damage.
// Uses the same inventory, launch physics and terrain as human controls.
public static class ObjectHeadAIUtility
{
    public static float Exposure(TurnCharacterController actor,IReadOnlyList<TurnCharacterController> roster,TerrainManager terrain)
    {
        float score=0;Vector2 point=actor.GetComponent<CharacterCombat>().KnockbackCenter;
        foreach(var enemy in roster)
        {
            if(enemy==null || ObjectHeadAIPlanner.SameTeam(actor,enemy) || enemy.GetComponent<CharacterCombat>()?.IsDead!=false)continue;
            Vector2 from=enemy.GetComponent<CharacterCombat>().KnockbackCenter;
            if(terrain!=null && terrain.TryCheckTerrainHit(from,point,out _))continue;
            score+=Mathf.Lerp(16,3,Mathf.Clamp01(Vector2.Distance(from,point)/22));
        }
        return score;
    }
    public static bool TryBest(TurnCharacterController actor,IReadOnlyList<TurnCharacterController> roster,TerrainManager terrain,
        CommonHeadInventory inventory,CommonHeadUseController use,out ObjectHeadAIPlanner.Shot best)
    {
        best=default;if(inventory==null || use==null || terrain==null)return false;
        var combat=actor.GetComponent<CharacterCombat>();var nav=new ObjectHeadAINavigation(actor,terrain);
        bool trapped=!nav.CanStartToward(-1) && !nav.CanStartToward(1);
        var enemy=roster.Where(c=>c!=null && !ObjectHeadAIPlanner.SameTeam(actor,c) && c.GetComponent<CharacterCombat>()?.IsDead==false)
            .OrderBy(c=>Vector2.Distance(actor.transform.position,c.transform.position)).FirstOrDefault();
        if(enemy==null)return false;
        float exposure=Exposure(actor,roster,terrain);
        for(int slot=0;slot<CommonHeadInventory.SlotCount;slot++)
        {
            var type=inventory.GetSlot(slot);float score=0,power=1;Vector2 direction=Vector2.up,landing=actor.transform.position;
            if(type==CommonHeadType.IronHelmet && combat.ShieldAbsorption==0)
                score=exposure>0?Mathf.Min(22,5+exposure*.35f+(1-combat.CurrentHp/(float)combat.MaxHp)*15):0;
            else if(type==CommonHeadType.Eraser && trapped)
            {
                float radius=ObjectHeadEraserVisual.Radius(1,actor.GetComponent<Collider2D>());
                Vector2 center=combat.KnockbackCenter;int walls=0;
                for(int i=0;i<9;i++)
                {float angle=Mathf.PI*i/8;if(terrain.IsSolidWorld(center+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*radius*.7f))walls++;}
                // Erasing the supporting floor is allowed only with solid, non-water ground below the erased disk.
                var from=center+Vector2.down*(radius+.15f);
                bool floor=terrain.TryCheckTerrainHit(from,from+Vector2.down*8,out var ground) && ground.point.y>terrain.TerrainOriginWorld.y+.65f;
                if(walls>=2 && floor)score=24+walls;
            }
            else if(type==CommonHeadType.Mobility)
            {
                foreach(float side in new[]{-1f,1f})foreach(float angle in new[]{35f,55f,75f})foreach(float charge in new[]{.4f,.7f,1f})
                {
                    Vector2 aim=new Vector2(Mathf.Cos(angle*Mathf.Deg2Rad)*side,Mathf.Sin(angle*Mathf.Deg2Rad));
                    if(!TryJetLanding(actor,terrain,nav,use,aim,charge,out var destination))continue;
                    float gain=Vector2.Distance(actor.transform.position,enemy.transform.position)-Vector2.Distance(destination,enemy.transform.position);
                    float value=gain*2+Mathf.Max(0,destination.y-actor.transform.position.y)*1.5f+(trapped?12:0)-4;
                    if(value>score){score=value;direction=aim;power=charge;landing=destination;}
                }
            }
            if(score>.5f && (!best.valid || score>best.score))best=new ObjectHeadAIPlanner.Shot{
                valid=true,commonSlot=slot,commonType=type,tacticalUtility=true,direction=direction,power=power,score=score,impact=landing};
        }
        return best.valid;
    }
    private static bool TryJetLanding(TurnCharacterController actor,TerrainManager terrain,ObjectHeadAINavigation nav,
        CommonHeadUseController use,Vector2 direction,float charge,out Vector2 landing)
    {
        landing=default;var body=actor.GetComponent<Rigidbody2D>();var bounds=actor.GetComponent<Collider2D>().bounds;
        Vector2 start=bounds.center,point=start,velocity=direction*Mathf.Lerp(use.MinJetJumpSpeed,use.MaxJetJumpSpeed,charge)/Mathf.Max(.1f,body.mass);
        const float step=.02f;
        for(float t=0;t<3.2f;t+=step)
        {
            velocity.y=Mathf.Max(velocity.y-actor.NavigationExternalGravity(t)*step,-actor.NavigationMaxFallSpeed);Vector2 next=point+velocity*step;
            if(!nav.Clear(next))
            {
                if(velocity.y>=0 || !terrain.TryCheckTerrainHit(point,next+Vector2.down*bounds.extents.y,out var hit))return false;
                landing=hit.point+Vector2.up*(bounds.extents.y+.07f);
                return hit.point.y>terrain.TerrainOriginWorld.y+.65f && nav.Clear(landing) && Vector2.Distance(start,landing)>1.5f;
            }
            point=next;
        }
        return false;
    }
    public static float TeleportScore(TurnCharacterController actor,IReadOnlyList<TurnCharacterController> roster,TerrainManager terrain,Vector2 origin,Vector2 impact)
    {
        if(terrain==null || Vector2.Distance(origin,impact)<2)return 0;
        var nav=new ObjectHeadAINavigation(actor,terrain);
        if(!nav.GroundAt(impact.x,impact.y,out var landing) || Vector2.Distance(landing,impact)>2.2f)return 0;
        float before=float.PositiveInfinity,after=float.PositiveInfinity;
        foreach(var enemy in roster)
        {
            if(enemy==null || ObjectHeadAIPlanner.SameTeam(actor,enemy) || enemy.GetComponent<CharacterCombat>()?.IsDead!=false)continue;
            before=Mathf.Min(before,Vector2.Distance(origin,enemy.transform.position));after=Mathf.Min(after,Vector2.Distance(landing,enemy.transform.position));
        }
        if(after<1.2f || !float.IsFinite(before))return 0;
        bool trapped=!nav.CanStartToward(-1) && !nav.CanStartToward(1);
        return Mathf.Max(0,(before-after)*2+(trapped?18:0)-4);
    }
}
