using UnityEngine;
using Wildfire.Core;
using Wildfire.Playground;

namespace Wildfire.Research;

// Paused planning and review for the disposable ridge. The interface can
// submit one marking plan. The native workplace chooses who does the job.
public sealed partial class GroveBreakControls : MonoBehaviour
{
    private static readonly string[] Compass={"E","NE","N","NW","W","SW","S","SE"};
    private static readonly Color Amber=new(1f,.77f,.43f);
    private static readonly Color Mint=new(.51f,.94f,.82f);
    private static readonly Color Ink=new(.045f,.10f,.14f,.97f);
    private GroveSite site;
    private int Spark => trial.Ignition;
    private int North => Spark+site.Extent.Columns;
    private int delivered,hydrated,available;
    private GroveTank tank;
    internal int ProtectedWater => trial.Routes!=null ? reserve : selection=="fill" ? 120 : 160;
    private Vector3[] points;
    private GroveTrial trial;
    private string atSpark,nextWind;
    private GroveWind recording;
    private string selection="none";
    private int step,waiting,alive,burning,spent,scorched;
    internal bool Submitted { get; private set; }
    internal bool Reviewed { get; private set; }
    internal string Selection => selection;

    internal void Configure(GroveSite site,GroveTrial trial,GroveWind wind,GroveTank tank)
    {
        this.site=site;
        if (trial.PlanPond)
        {
            this.tank=tank;
            available=tank.Available;
            selection="hold";
        }
        points=new Vector3[site.Extent.Count];
        this.trial=trial;
        recording=wind;
        UpdateForecast();
        for (int i=0;i<points.Length;i++)
        {
            var p=site.Position(i);
            points[i]=new Vector3(p.x+.5f,p.z+1.65f,p.y+.5f);
        }
    }

    private void UpdateForecast()
    {
        int start=trial.SparkStep;
        atSpark=Forecast(recording,start);
        nextWind="No change in the recorded wind";
        var first=recording.At(start);
        for (int t=start+GroveVolume.Interval;t<trial.FinalStep;t+=GroveVolume.Interval)
        {
            if (recording.At(t).Equals(first)) continue;
            nextWind=$"{trial.GameSeconds(t-start):0.0} s later          {Forecast(recording,t)}";
            break;
        }
    }

    internal void Waiting() => waiting++;

    internal void Observe(GroveVolume grove,int fires,int atFlag,GroveRoots roots)
    {
        delivered=atFlag;
        step=grove.Tick;
        burning=fires;
        alive=spent=scorched=hydrated=0;
        for (int i=0;i<points.Length;i++)
        {
            var tree=grove.Fuel[i];
            if (tree==null || site.PriorDead[i]) continue;
            if (tree.Damage==PineDamage.Exhausted) spent++;
            else
            {
                alive++;
                if (roots!=null && roots.Supply[i].Fraction>0) hydrated++;
            }
            if (tree.Damage==PineDamage.Scorched) scorched++;
        }
    }

    private void Marker(int tile,float scale,string text,Color color)
    {
        var camera=Camera.main;
        if (!camera) return;
        var p=camera.WorldToScreenPoint(points[tile]);
        if (p.z<=0) return;
        float x=p.x/scale,y=(Screen.height-p.y)/scale;
        var box=new Rect(x-17,y-14,34,28);
        GUI.color=Ink;
        GUI.DrawTexture(box,Texture2D.whiteTexture);
        GUI.color=color;
        GUI.DrawTexture(new Rect(x-17,y+13,34,3),Texture2D.whiteTexture);
        GUI.Label(box,text,new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold});
    }

    private void Plan(float scale)
    {
        Marker(Spark,scale,"!",Amber);
        if (trial.PlanPond)
        {
            if (direct) return;
            int tile=trial.Routes==null ? 12+9*site.Extent.Columns : PondOrder.Tile(outlet);
            Marker(tile,scale,"P",Mint);
            return;
        }
        Marker(Spark+1,scale,"E",selection=="east" ? Mint : Color.white);
        Marker(North,scale,"N",selection=="north" ? Mint : Color.white);
    }

    private void Pick(int x,string id,string text)
    {
        GUI.color=selection==id ? Mint : Color.white;
        if (GUI.Button(new Rect(x,135,94,38),text)) selection=id;
    }

    private static string Forecast(GroveWind wind,int step)
    {
        var (d,k)=wind.At(step);
        var flow=new Vector2(d.x,-d.y)*k;
        int octant=Mathf.RoundToInt(Mathf.Atan2(flow.y,flow.x)*4/Mathf.PI);
        return flow.magnitude<.005f ? "Calm" : $"Toward {Compass[(8+octant)%8]}    {flow.magnitude:F2} tiles/s";
    }

    private void Timing(int x,bool late,string title)
    {
        GUI.color=(trial.SparkStep==240)==late ? Mint : Color.white;
        if (!GUI.Button(new Rect(x,239,144,36),title)) return;
        trial.SetLateIgnition(late);
        UpdateForecast();
    }

    private void Pond()
    {
        GUI.Label(new Rect(16,40,300,24),"Dry riverbed      /      P marks the pond");
        GUI.Label(new Rect(16,64,300,24),$"{available} water available      /      30 to fill");
        GUI.Label(new Rect(16,88,300,24),"Spark in 6 s      /      "+atSpark);
        GUI.color=Amber;
        GUI.Label(new Rect(16,114,300,24),"How much water should the tank protect?");
        GUI.color=selection=="hold" ? Mint : Color.white;
        if (GUI.Button(new Rect(16,140,144,36),"Keep 160")) selection="hold";
        GUI.color=selection=="fill" ? Mint : Color.white;
        if (GUI.Button(new Rect(168,140,144,36),"Keep 120")) selection="fill";
        GUI.color=Color.white;
        bool fill=available-ProtectedWater>=GroveTank.Cost;
        GUI.Label(new Rect(16,180,300,24),fill ? $"Fill the pond. Leave {available-GroveTank.Cost} available." : "Keep the pond empty.");
        GUI.color=Mint;
        if (GUI.Button(new Rect(16,210,296,40),"Start trial")) Submitted=true;
    }

    private void Choose()
    {
        GUI.Label(new Rect(16,40,300,24),trial.Forest ? "120 live pines    /    ! marks the first spark" : "66 pines    /    ! marks the first spark");
        GUI.Label(new Rect(16,66,300,22),"Wind at spark      "+atSpark);
        GUI.Label(new Rect(16,88,300,22),nextWind);
        GUI.color=Amber;
        GUI.Label(new Rect(16,111,300,22),"Pick a pine to harvest before ignition");
        Pick(16,"none","No cut");
        Pick(117,"east","E    East");
        Pick(218,"north","N    North");
        GUI.color=Color.white;
        GUI.Label(new Rect(16,180,300,24),selection=="none" ? "Keep every tree. Start without a delay." :
            "Wait for the lumberjack to collect two logs.");
        if (trial.PlanIgnition)
        {
            GUI.color=Amber;
            GUI.Label(new Rect(16,210,300,24),"Light the pine after preparation");
            Timing(16,false,"After 6 s");
            Timing(168,true,"After 36 s");
            GUI.color=Color.white;
            GUI.Label(new Rect(16,280,300,24),"Trees dry while you wait.");
        }
        GUI.color=Mint;
        if (GUI.Button(new Rect(16,trial.PlanIgnition ? 310 : 210,296,40),"Start trial")) Submitted=true;
    }

    private void Status()
    {
        float prep=trial.GameSeconds(waiting*GroveVolume.Interval);
        bool harvest=!trial.PlanPond && selection!="none";
        if (trial.PlanPond)
            GUI.Label(new Rect(16,42,300,24),Order==null ? tank.Receipt ?? "Waiting for the tank" : CrewStatus());
        else
            GUI.Label(new Rect(16,42,300,24),harvest ? $"Harvest {selection}     /     {prep:0.0} s of preparation" : "Intact grove    /    no harvest");
        if (step==0 && !trial.PlanPond)
        {
            GUI.color=Mint;
            GUI.Label(new Rect(16,80,300,24),"Waiting for the lumberjack");
            GUI.color=Color.white;
            GUI.Label(new Rect(16,112,300,48),"The fire clock starts once both logs are\noff the ground.");
            return;
        }
        string activity=step<=trial.SparkStep ? $"Spark in {trial.GameSeconds(trial.SparkStep-step):0.0} s" : $"{burning} burning";
        GUI.Label(new Rect(16,74,300,22),$"Fire clock     {trial.GameSeconds(step):0.0} s     /     {activity}");
        GUI.color=Mint;
        GUI.Label(new Rect(16,105,300,24),$"{alive} live pines    /    {spent} burned out");
        GUI.color=Color.white;
        string wood=harvest ? (delivered==2 ? "2 logs at the flag" : "2 logs in transit") : "no harvest";
        if (trial.PlanPond) wood=$"{hydrated} on moist soil";
        GUI.Label(new Rect(16,134,300,24),$"{scorched} scorched     /     {wood}");
        if (step<trial.FinalStep) return;
        GUI.color=Amber;
        GUI.Label(new Rect(16,173,300,26),burning>0 ? "Time limit reached    /    fire still active" : "Trial complete    /    simulation paused");
        GUI.color=Mint;
        if (GUI.Button(new Rect(16,210,296,40),"Finish review")) Reviewed=true;
    }

    private void OnGUI()
    {
        if (trial==null) return;
        float scale=Mathf.Clamp(Screen.height/760f,.8f,2f);
        var matrix=GUI.matrix;
        var color=GUI.color;
        GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
        if (!Submitted) Plan(scale);
        else if (!trial.PlanPond && step==0 && selection!="none")
            Marker(selection=="east" ? Spark+1 : North,scale,"X",Mint);
        int height=Submitted ? (step<trial.FinalStep ? 182 : 266)
            : trial.Routes!=null ? 502 : trial.PlanIgnition ? 366 : 266;
        float top=Mathf.Clamp(Screen.height/scale-height-10,0,132);
        GUI.BeginGroup(new Rect(Screen.width/scale-344,top,328,height));
        GUI.color=Ink;
        GUI.DrawTexture(new Rect(0,0,328,height),Texture2D.whiteTexture);
        GUI.color=Amber;
        GUI.Label(new Rect(16,10,300,23),trial.PlanPond ? "WILDFIRE     /     IRRIGATION" : trial.Forest ? "WILDFIRE     /     FOREST DRILL" : "WILDFIRE     /     RIDGE CLEARING");
        GUI.color=Color.white;
        if (Submitted) Status();
        else if (trial.Routes!=null) Crew();
        else if (trial.PlanPond) Pond();
        else Choose();
        GUI.EndGroup();
        GUI.matrix=matrix;
        GUI.color=color;
    }
}
