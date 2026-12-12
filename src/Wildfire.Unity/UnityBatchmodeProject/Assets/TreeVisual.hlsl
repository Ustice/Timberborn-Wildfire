StructuredBuffer<float> Ash;
int Tree;
float4 Burn; // intensity, water height, wind, close view

void treeSample(float3 p, float3 r, float ds, inout float3 C, inout float T)
{
    float dist=length(r.xz);
    float y=p.y;
    if (y<.1)
    {
        int2 cell=int2(p.xz*Size.xz/Extent.xz);
        float ash=Ash[cell.x+Size.x*cell.y]*(.35+hash(floor(p.xz*33)));
        float3 ground=float3(.24,.32,.2)*(.83+.2*hash(floor(p.xz*4)));
        C+=T*lerp(ground,float3(.83,.79,.7),1-exp(-ash*145));
        T=0;
        return;
    }
    if(y<Burn.y && dist<2.3)
    {
        float wave=sin(8*p.x+3*Time+2*sin(4*p.z-Time));
        float opacity=y>Burn.y-.1 ? .48 : .045;
        C+=T*opacity*float3(.17,.62,.78)*(.89+.11*wave);
        T*=1-opacity;
    }
    if(dist>2.2)return;
    float h=y-.32;
    float angle=atan2(r.z,r.x);
    float foliage=(3.91-y)*.34+.08-.28*frac((y-.8)/.96);
    if(y>2.71) foliage=(3.75-y)*.49;
    foliage*=1+.095*cos(7*angle)+.06*sin(11*angle+3*y);
    float charred=saturate((Time-1)*.17);
    float3 leaves=lerp(float3(.25,.58,.34),float3(.19,.13,.108),charred);
    float3 wood=float3(.49,.27,.13)*(1-.52*charred);
    float light=.88-.26*cos(angle)+.09*cos(16*angle);
    float fire=Burn.x;
    float2 drift=r.xz-float2(.23*Burn.z*max(h,0),0);
    float s=Time*6-4*y;
    float2 bend=.13*float2(sin(s+cos(s*.37)),cos(s*1.31));
    float d=length(drift+bend);
    float flicker=.24*sin(8*angle+Time*7-3*h)+.15*cos(5*angle-Time*4);
    float tip=(3.75+flicker*2+.45*sin(17*r.x+9*r.z+Time*8))*fire;
    float flame=saturate((tip-h)*1.2)*saturate((.92-.14*h-d+.2*flicker)*5)*fire;
    C+=T*ds*(float3(1,.26,.02)*fire*.68*exp(-d*1.8)+flame*float3(1.2,.39,.028));
    if((dist<.18 && y<3.02) || (y>.8 && dist<foliage))
    {
        if(y>3.74)return;
        float3 material=dist<.18 ? wood : leaves*(.7+.45*frac((y-.8)/.88));
        C+=T*(material*light+float3(.62,.15,.02)*flame);
        T=0;
    }
}

// Original analytic particles. Evaluate birth and position from simulation
// time, so a pause, seek or accelerated replay has no render-clock drift.
float randomParticle(uint id, uint channel)
{
    uint n=id*1664525u+channel*1013904223u;
    n^=n>>16;
    n*=0x7feb352du;
    n^=n>>15;
    n*=0x846ca68bu;
    n^=n>>16;
    return (n & 0x00ffffffu)/16777216.0;
}

float3 sparks(float3 origin, float3 ray, float stop)
{
    float3 center=float3(6,1.75,4);
    float3 relative=origin-center;
    if (Burn.x<=0 || length(cross(relative,ray))>4) return 0;
    float3 light=0;
    float latest=floor((Time-1)*50);
    [loop] for(int i=0;i<200 && i<=latest;i++)
    {
        uint id=(uint)latest-i;
        float birth=1+id*.02;
        float age=Time-birth;
        float u=age/(3+randomParticle(id,5));
        if(u>=1 || randomParticle(id,9)>Burn.x) continue;
        float angle=6.283*randomParticle(id,2);
        float radius=.28+.68*randomParticle(id,3);
        float y=.33+age*(.75+.53*randomParticle(id,1));
        float windAge=max(0,Time-max(birth,4));
        float3 p=float3(6+radius*cos(angle)+.13*windAge*windAge,y,
                        4+radius*sin(angle)+.11*sin(4*age+angle));
        float3 delta=p-origin;
        float t=dot(delta,ray);
        if(t>stop || p.y<Burn.y) continue;
        float size=(.12+.14*randomParticle(id,8))*(1-smoothstep(.28,1,u));
        float d=length(delta-t*ray)/max(.001,size);
        float intensity=(1-smoothstep(.28,1,d))*smoothstep(0,.12,u)*(1-u);
        float3 color=lerp(float3(1,.78,.09),float3(1,.14,.018),smoothstep(.18,.78,u));
        light+=intensity*color;
    }
    return light*Burn.x;
}
