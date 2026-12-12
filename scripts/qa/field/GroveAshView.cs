using System;
using System.IO;
using Timberborn.SoilContaminationSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Playground;

namespace Wildfire.Research;

// Research overlay. No soil writes. Follow native soil conditions each tick,
// or explicitly label one source for the paired transport experiment.
internal sealed class GroveAshView : IDisposable
{
    private readonly GroveSite site;
    private readonly GroveFallout fallout;
    private readonly string legend;
    private readonly StreamWriter samples;
    private readonly float[] fractions;
    private readonly Vector4[] columns;
    private readonly Color[] colors;
    private double settled,tagged;
    private int sampleStep;
    private readonly bool testTag;

    internal GroveGround Capture(int step)
    {
        if (step==0 || sampleStep!=step)
            throw new InvalidOperationException("Expected a final ash sample");
        var ground=new GroveGround(testTag,site.Extent.Count);
        for (int i=0;i<fractions.Length;i++)
        {
            var (mass,part)=GroveFallout.Deposit(columns,i,site.Extent);
            if (!site.GroundAt(i)) continue;
            if (part>mass+1e-5) throw new InvalidDataException("Excess tagged ash");
            ground.Add(i,new AshDeposit(mass,Math.Min(mass,part)));
        }
        return ground;
    }

    public GroveAshView(string path,GroveSite site,GroveTrial plan,ISoilContaminationService soil,
        GroveVolume grove,ComputeShader shader)
    {
        this.site=site;
        fractions=new float[site.Extent.Count];
        colors=new Color[site.Extent.Count];
        int count=0;
        for (int i=0;i<fractions.Length;i++)
        {
            if (grove.Fuel[i]==null || !soil.SoilIsContaminated(site.Position(i))) continue;
            fractions[i]=1;
            count++;
        }
        Debug.Log($"GROVE contaminated soil under {count} pines");
        legend="Soil during burn";
        testTag=plan.TagSpark;
        if (testTag)
        {
            Array.Clear(fractions,0,fractions.Length);
            fractions[plan.Ignition]=1;
            legend="Test tag on first pine";
        }
        fallout=grove.Fallout ?? grove.TrackFallout(shader,fractions);
        if (!fallout.Fractions.SequenceEqual(fractions))
            throw new InvalidDataException("Restored smoke sources disagree with the trial");
        columns=new Vector4[fallout.Columns.count];
        samples=new StreamWriter(new FileStream(Path.Combine(path,"deposits.csv"),FileMode.CreateNew,FileAccess.Write,FileShare.Read));
        samples.WriteLine("tick,x,y,ash,tagged");
    }

    internal void SampleSources(int step,GroveSite site,GroveFuel fuel,ISoilContaminationService soil)
    {
        if (testTag) return;
        bool changed=step==0;
        for (int i=0;i<fractions.Length;i++)
        {
            if (fuel[i]==null) continue;
            float tag=soil.SoilIsContaminated(site.Position(i)) ? 1 : 0;
            if (fractions[i]==tag) continue;
            fractions[i]=tag;
            changed=true;
        }
        if (!changed) return;
        fallout.UpdateSources(fractions);
        var mask=new char[fractions.Length];
        for (int i=0;i<mask.Length;i++) mask[i]=fractions[i]==0 ? '0' : '1';
        Debug.Log($"GROVE sources {step} {new string(mask)}");
    }

    public void Observe(int step)
    {
        int tick=step/GroveVolume.Interval;
        if (tick%50!=0) return;
        fallout.Columns.GetData(columns);
        sampleStep=step;
        settled=tagged=0;
        double lost=0,lostTag=0;
        for (int i=0;i<colors.Length;i++)
        {
            var (mass,part)=GroveFallout.Deposit(columns,i,site.Extent);
            if (!site.GroundAt(i))
            {
                lost+=mass;
                lostTag+=part;
                mass=part=0;
            }
            int x=i%site.Extent.Columns, y=i/site.Extent.Columns;
            samples.WriteLine(FormattableString.Invariant($"{tick},{x},{y},{mass:R},{part:R}"));
            settled+=mass;
            tagged+=part;
            var tint=Color.Lerp(new Color(1,.78f,.48f),new Color(.78f,.44f,1f),mass>0 ? (float)(part/mass) : 0);
            colors[i]=Color.Lerp(new Color(.13f,.22f,.26f),tint,Mathf.Sqrt((float)mass*.25f));
        }
        if (lost>0)
            Debug.Log(FormattableString.Invariant($"GROVE below {tick} {lost:R} {lostTag:R}"));
        Debug.Log(FormattableString.Invariant($"GROVE ash {tick} {settled:F6} {tagged:F6}"));
    }

    internal void Draw()
    {
        GUI.color=new Color(1,.78f,.48f);
        GUI.Label(new Rect(14,194,248,22),$"Ash {settled:0.00}    Tagged {tagged:0.00}    {sampleStep*.15f:0}s");
        for (int i=0;i<colors.Length;i++)
        {
            GUI.color=colors[i];
            GUI.DrawTexture(new Rect(15+i%16*15,223+(7-i/16)*15,14,14),Texture2D.whiteTexture);
        }
        GUI.color=new Color(.85f,.65f,1f);
        GUI.Label(new Rect(14,348,248,22),$"Purple    /    {legend}");
    }

    public void Dispose() => samples.Dispose();
}
