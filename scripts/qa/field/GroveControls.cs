using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Research;

// Disposable trial UI. Only the simulation tick can consume a release request.
public sealed class GroveControls : MonoBehaviour
{
    public bool Running { get; private set; }
    public bool OpenGround { get; private set; }
    public bool Automatic { get; private set; } = true;
    public bool Hold { get; private set; }
    private GroveTank tank;
    private int available;
    private bool requested, denied;
    private int step, burning, dead, released;
    private float depth;
    private readonly Vector3[] strip = new Vector3[6];

    internal void Configure(GroveSite site, GroveTank supply)
    {
        tank=supply;
        available=tank?.Available ?? 0;
        for (int i=0; i<strip.Length; i++)
        {
            var p=site.Position(7+(i+1)*GroveFuel.Width);
            strip[i]=new Vector3(p.x+.5f,p.z+.1f,p.y+.5f);
        }
    }

    private void MarkTiles(float scale)
    {
        var camera=Camera.main;
        if (!camera || released!=0) return;
        GUI.color=new Color(.45f,.94f,1f,.86f);
        foreach (var target in strip)
        {
            Vector3 p=camera.WorldToScreenPoint(target);
            if (p.z<=0) continue;
            float x=p.x/scale, y=(Screen.height-p.y)/scale;
            GUI.DrawTexture(new Rect(x-8,y-2,16,4),Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x-2,y-8,4,16),Texture2D.whiteTexture);
        }
    }

    public bool Observe(int tick, GroveFuel fuel, int fires, float meanDepth)
    {
        step=tick;
        burning=fires;
        depth=meanDepth;
        dead=0;
        bool threatened=false;
        for (int i=0;i<GroveFuel.Count;i++)
        {
            var tree=fuel[i];
            if (tree==null) continue;
            if (tree.Damage==PineDamage.Exhausted) dead++;
            if (i%GroveFuel.Width==7 && tree.Rate>0) threatened=true;
        }
        if (released>0 || !(requested || (Automatic && threatened))) return false;
        released=tick;
        return true;
    }

    internal void Denied() => denied=true;
    internal void ConfirmRelease() =>
        Debug.Log($"GROVE release {step} {(requested ? "manual" : "sensor")}");

    private void Plan()
    {
        GUI.Label(new Rect(14,32,248,22),"Protect 59 pines with one water release.");
        if (GUI.Button(new Rect(14,60,242,30),OpenGround ? "Site    /    Open ground" : "Site    /    Channel"))
            OpenGround=!OpenGround;
        if (GUI.Button(new Rect(14,96,242,30),Automatic ? "Release    /    First flame in strip" : "Release    /    Manual only"))
            Automatic=!Automatic;
        if (!OpenGround && GUI.Button(new Rect(14,132,242,30),Hold ? "Outlet    /    Keep closed" : "Outlet    /    Open after 12 s"))
            Hold=!Hold;
        if (tank!=null)
        {
            GUI.Label(new Rect(14,172,246,22),$"Tank    {available} free     Flood costs {GroveTank.Cost}");
            int floor=tank.Reserve.Protected;
            if (GUI.Button(new Rect(14,200,38,30),"-") && floor>0) floor--;
            if (GUI.Button(new Rect(218,200,38,30),"+") && floor<int.MaxValue) floor++;
            tank.Reserve=new WaterReserve(floor);
            GUI.Label(new Rect(72,204,144,22),$"Protect {floor} water");
            bool ok=tank.Reserve.CanRelease(available,GroveTank.Cost);
            GUI.color=ok ? new Color(.65f,1f,.86f) : new Color(1f,.68f,.4f);
            GUI.Label(new Rect(14,237,244,22),ok ? $"Ready    /    {available-GroveTank.Cost} would remain" : "Release blocked by reserve");
        }
        GUI.color=new Color(.65f,1f,.86f);
        if (GUI.Button(new Rect(14,tank==null?174:270,242,36),"Start trial")) Running=true;
    }

    private void OnGUI()
    {
        float scale=Mathf.Clamp(Screen.height/850f,0.8f,2f);
        var matrix=GUI.matrix;
        var prior=GUI.color;
        GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
        MarkTiles(scale);
        int height=Running ? 192 : tank==null ? 224 : 320;
        GUI.BeginGroup(new Rect(Screen.width/scale-286,128,270,height));
        GUI.color=new Color(.06f,.12f,.14f,.96f);
        GUI.DrawTexture(new Rect(0,0,270,height),Texture2D.whiteTexture);
        GUI.color=new Color(1f,.78f,.45f);
        GUI.Label(new Rect(14,8,248,22),"WILDFIRE    /    PINE GROVE    ·    TRIAL");
        GUI.color=Color.white;
        if (!Running) Plan();
        else
        {
            GUI.Label(new Rect(14,32,248,22),$"{59-dead} alive     {burning} burning     {dead} lost");
            GUI.Label(new Rect(14,56,248,22),$"{(OpenGround ? "Open ground" : "Channel")}     Depth {depth:0.00}     {step/40f:0.0} s");
            GUI.Label(new Rect(14,84,248,22),denied ? "Release blocked by reserve" : released!=0 ? $"Water released at {released/40f:0.0} s" :
                Automatic ? "Armed for first flame in strip" : "Waiting for manual release");
            GUI.color=new Color(.65f,1f,.86f);
            if (released!=0 || requested)
                GUI.Label(new Rect(14,130,248,30),released==0 ? "Queued for next game tick" : tank?.Receipt ?? "Reserve empty");
            else if (GUI.Button(new Rect(14,124,242,42),tank==null ? "Release all 6 units now" : $"Spend {GroveTank.Cost} water now"))
                requested=true;
        }
        GUI.EndGroup();
        GUI.matrix=matrix;
        GUI.color=prior;
    }
}
