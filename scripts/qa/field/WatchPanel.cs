#if RUNNER_DRILL
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Research;

// One settlement decision. The runner is chosen by the native workplace.
public sealed class WatchPanel : MonoBehaviour
{
    private RunnerDuty duty;
    private GroveTrial trial;
    private int remaining,burning,lost,flag,initialLogs;
    internal bool Started { get; private set; }
    internal bool Reviewed { get; private set; }
    internal bool Complete { get; private set; }
    private static readonly Color Amber=new(1,.78f,.46f);
    private static readonly Color Mint=new(.52f,.94f,.82f);
    private static readonly Color Ink=new(.045f,.10f,.14f,.97f);

    internal void Configure(RunnerDuty offer,int ticks,GroveTrial settings)
    {
        duty=offer;
        trial=settings;
        remaining=ticks;
    }

    internal void Observe(GroveSite site,GroveFuel fuel,int ticks,int fires,int logs,bool done)
    {
        remaining=ticks;
        burning=fires;
        if (!duty.Complete) initialLogs=logs;
        flag=logs-initialLogs;
        Complete=done;
        lost=0;
        for (int i=0;i<site.Extent.Count;i++)
            if (!site.PriorDead[i] && fuel[i]?.Damage==PineDamage.Exhausted) lost++;
    }

    private static void Line(int y,string text,Color color)
    {
        GUI.color=color;
        GUI.Label(new Rect(15,y,308,26),text);
    }

    private void Resume()
    {
        Line(42,"Saved during a fire",Amber);
        Line(73,$"Fire clock   {duty.Step*.15f:0.0} s     /     paused",Color.white);
        if (duty.BackupTrial)
        {
            Line(108,$"{duty.Station} flag paused   /   returning water",Mint);
            Line(136,"One bucket still in hand.",Color.white);
            Line(164,duty.AllowBackup ? "The other flag may respond after return." : "The other flag will stand down.",Color.white);
            Line(192,trial.Shift ? (duty.StayOnWatch ? "Stay on watch for later fires" : "Stand down after this fire") :
                $"Reserve   /   {duty.Reserve.Protected} per tank",Amber);
        }
        else
        {
            Line(108,"The lumberjack is carrying one water.",Mint);
            Line(136,"The tank has already paid for this trip.",Color.white);
            Line(164,"The worker will try to reach the pine.",Color.white);
            Line(192,"Watch for the Water marker.",Amber);
        }
        GUI.color=Mint;
        if (!GUI.Button(new Rect(14,233,304,40),"Continue trip")) return;
        Started=true;
        Debug.Log($"WATCH resumed {duty.Step}");
    }

    private void ReservePlan()
    {
        Line(41,"How much water should each tank keep?",Amber);
        Line(66,"A competing order will leave 20 free.",Color.white);
        bool high=duty.Reserve.Protected==120;
        GUI.color=high ? Mint : Color.white;
        if (GUI.Button(new Rect(14,100,148,40),"Protect 120")) duty.Reserve=new WaterReserve(120);
        GUI.color=high ? Color.white : Mint;
        if (GUI.Button(new Rect(170,100,148,40),"Protect 20")) duty.Reserve=new WaterReserve(20);
        Line(150,"The small tank holds 30.",Color.white);
        Line(179,high ? "Keep the small tank in reserve." : "The small tank can supply a bucket.",Mint);
        GUI.color=Mint;
        if (!GUI.Button(new Rect(14,233,304,40),"Start trial")) return;
        Started=true;
        Debug.Log("WATCH selected allow=True");
    }

    private void StorageDrill()
    {
        Line(42,duty.Recall ? "Practice returning a bucket" : "Practice losing a tank mid-trip",Amber);
        Line(76,duty.Recall ? "A worker will take water, then turn back." : "A worker will take water to a pine.",Color.white);
        Line(103,duty.Removal!=null ? "This copy will lose the pickup tank." : "The first tank will go offline.",Color.white);
        Line(130,duty.Recall ? "Watch what happens when another tank" : "Can the worker finish the trip",Mint);
        Line(153,duty.Recall ? "has room for the water." : "with the bucket already in hand?",Mint);
        Line(194,duty.Recall ? "Drill only   /   the fire will keep spreading" : "One bucket   /   protect 120 water",Amber);
        GUI.color=Mint;
        if (!GUI.Button(new Rect(14,233,304,40),"Start drill")) return;
        Started=true;
        Debug.Log("WATCH selected allow=True");
    }

    private void ShiftPlan()
    {
        Line(41,"Two flags share the first emergency.",Color.white);
        Line(66,"Keep watch after the first fire?",Amber);
        GUI.color=duty.StayOnWatch ? Mint : Color.white;
        if (GUI.Button(new Rect(14,100,148,40),"Stay on watch")) duty.StayOnWatch=true;
        GUI.color=duty.StayOnWatch ? Color.white : Mint;
        if (GUI.Button(new Rect(170,100,148,40),"First fire only")) duty.StayOnWatch=false;
        Line(150,"One bucket per fire   /   reserve 120",Mint);
        Line(174,"Backup takes over if a flag closes.",Color.white);
        Line(201,duty.StayOnWatch ? "Either flag may answer the next fire." : "Keep both crews logging afterward.",Amber);
        GUI.color=Mint;
        if (!GUI.Button(new Rect(14,233,304,40),"Start trial")) return;
        Started=true;
        Debug.Log("GROVE shift v2");
        Debug.Log($"GROVE watch stay={duty.StayOnWatch}");
        Debug.Log($"WATCH backup allow={duty.AllowBackup}");
    }

    private void BackupPlan()
    {
        Line(41,"The first flag will pause mid-trip.",Color.white);
        Line(66,"May the other flag send a worker?",Amber);
        GUI.color=duty.AllowBackup ? Mint : Color.white;
        if (GUI.Button(new Rect(14,100,148,40),"Send backup")) duty.AllowBackup=true;
        GUI.color=duty.AllowBackup ? Color.white : Mint;
        if (GUI.Button(new Rect(170,100,148,40),"Stand down")) duty.AllowBackup=false;
        Line(150,"One bucket   /   protect 120 water",Mint);
        Line(174,"The first worker returns the water.",Color.white);
        Line(201,duty.AllowBackup ? "The other flag can try again." : "Neither flag will try again.",Amber);
        GUI.color=Mint;
        if (!GUI.Button(new Rect(14,233,304,40),"Start trial")) return;
        Started=true;
        Debug.Log($"WATCH backup allow={duty.AllowBackup}");
    }

    private void Plan()
    {
        Line(41,trial.Front ? "A late pickup   /   fire spreads ahead" :
            "A pine will ignite after the next shift starts.",Color.white);
        Line(66,duty.Pair ? "May either flag send a free worker?" : "May the flag lend a worker to carry water?",Amber);
        GUI.color=duty.Allow ? Mint : Color.white;
        if (GUI.Button(new Rect(14,100,148,40),"Allow one bucket")) duty.Allow=true;
        GUI.color=duty.Allow ? Color.white : Mint;
        if (GUI.Button(new Rect(170,100,148,40),"Keep all water")) duty.Allow=false;
        Line(150,duty.Allow ? "Leave at least 120 free at pickup." : "No dispatch. Keep workers on logging.",Mint);
        if (trial.Front)
        {
            Line(174,$"This trial delays pickup until {duty.EarliestPickup*.15f:0} s.",Color.white);
            Line(201,trial.Detour ? "A second spark threatens the way back." : "Can the worker still reach the tree?",Amber);
        }
        else
        {
            Line(174,duty.Pair ? "Watch the log carrier finish the haul." : "Other workers can still use the tank.",Color.white);
            Line(201,"One dry valley   /   120 living pines",Color.white);
        }
        GUI.color=Mint;
        if (!GUI.Button(new Rect(14,233,304,40),"Start trial")) return;
        Started=true;
        Debug.Log($"WATCH selected allow={duty.Allow}");
    }

    private string Receipt()
    {
        if (duty.TargetOut) return duty.Loaded ? "Target burned out   /   returning water" : "Target burned out   /   water returned";
        if (duty.Declined) return "First fire only   /   no new withdrawal";
        if (duty.Incidents>1 && !duty.Retreated)
            return duty.Donor ? $"Fire {duty.Incidents}   /   {duty.Station} flag   /   reserve {duty.Reserve.Protected}" : "New fire   /   both flags on watch";
        bool logged=flag==2 && duty.Complete;
        if (duty.Retreated)
        {
            if (duty.Loaded) return "Flames ahead   /   turning back";
            return logged ? "Retreated   /   water back   /   2 logs" : "Retreated   /   bucket returned";
        }
        if (logged) return duty.Pair ? $"{duty.Station} worker delivered 2 logs" : "Back to logging   /   2 logs at flag";
        if (duty.BackupTrial && duty.Reassigned)
            return duty.Donor ? $"Backup from {duty.Station} flag" : "Water returned   /   alarm reopened";
        if (duty.BackupTrial && duty.Detached)
            return duty.Loaded ? $"{duty.Station} flag   /   one bucket to return" : "Water returned   /   stood down";
        if (duty.StorageStatus!=null)
        {
            if (duty.Loaded) return duty.Removal!=null ? "Pickup tank demolished" : "Pickup tank offline";
            return duty.Paid==0 ? "Bucket returned to the small tank" : "One bucket poured   /   tank offline";
        }
        if (duty.Demand!=null && duty.Step>=200 && duty.Step<240 && !duty.Loaded)
            return $"20 free   /   protect {duty.Reserve.Protected} per tank";
        return duty.Pair && duty.Donor ? $"{duty.Station} flag responded   /   reserve {duty.Reserve.Protected}" : duty.Receipt;
    }

    private void Live()
    {
        string timing=remaining>0 ? $"Next shift in {remaining*.6f:0} game seconds" :
            $"Fire clock   {duty.Step*.15f:0.0} s      /      {burning} burning";
        Line(42,timing,Color.white);
        Line(70,remaining>0 ? "Waiting for morning" : duty.Activity,Mint);
        var tank=duty.Plan?.Source;
        string water=duty.Loaded ? "1 in transit" : $"{duty.PreviousSpend+duty.Paid} spent on fire";
        var status=duty.StorageStatus ?? (tank && tank.Enabled
            ? $"Tank   {tank.UnreservedAmountInStock("Water")} free now" : duty.Plan==null ? "No tank selected" : "Tank offline");
        Line(99,$"{status}     /     {water}",Color.white);
        Line(126,$"Pines   {120-lost} alive     /     {lost} lost",Amber);
        Line(153,Receipt(),Color.white);
        if (!Complete) return;
        Line(191,burning==0 ? "Fire out    /    trial paused" : "Time limit    /    fire still active",Mint);
        GUI.color=Mint;
        if (GUI.Button(new Rect(14,232,304,40),"Finish review")) Reviewed=true;
    }

    private static void Marker(Vector3 target,float scale,string label,Color color)
    {
        var camera=Camera.main;
        if (!camera) return;
        var p=camera.WorldToScreenPoint(target);
        if (p.z<=0) return;
        var box=new Rect(p.x/scale-35,(Screen.height-p.y)/scale-13,70,24);
        GUI.color=Ink;
        GUI.DrawTexture(box,Texture2D.whiteTexture);
        GUI.color=color;
        GUI.Label(box,label,new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold});
    }

    private void OnGUI()
    {
        if (duty==null) return;
        float scale=Mathf.Clamp(Screen.height/760f,.8f,2f);
        var matrix=GUI.matrix;
        var color=GUI.color;
        GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
        if (remaining>0 || duty.Step<=40)
            Marker(new Vector3(duty.Tree.x+.5f,duty.Tree.z+2,duty.Tree.y+.5f),scale,"Spark",Amber);
        if (duty.Incidents>1 && duty.Open)
            Marker(new Vector3(duty.Tree.x+.5f,duty.Tree.z+2,duty.Tree.y+.5f),scale,"Fire",Amber);
        if (duty.OtherLoad() is Vector3 carrier)
            Marker(carrier+Vector3.up*1.4f,scale,"2 logs",Amber);
        if (duty.WaterHaul is Vector3 haul)
            Marker(haul+Vector3.up*1.4f,scale,"Haul",Amber);
        if (duty.Position is Vector3 point)
            Marker(point+Vector3.up*1.4f,scale,duty.Loaded ? "Water" : "Runner",Mint);
        GUI.BeginGroup(new Rect(Screen.width/scale-350,124,334,Started && !Complete ? 195 : 288));
        GUI.color=Ink;
        GUI.DrawTexture(new Rect(0,0,334,300),Texture2D.whiteTexture);
        Line(10,"WILDFIRE     /     FOREST WATCH",Amber);
        if (Started) Live();
        else if (duty.Demand!=null) ReservePlan();
        else if (duty.OutageTrial) StorageDrill();
        else if (duty.Loaded) Resume();
        else if (trial.Shift) ShiftPlan();
        else if (duty.BackupTrial) BackupPlan();
        else Plan();
        GUI.EndGroup();
        GUI.color=color;
        GUI.matrix=matrix;
    }
}
#endif
