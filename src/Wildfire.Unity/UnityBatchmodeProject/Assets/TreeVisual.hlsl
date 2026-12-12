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
    C+=T*ds*(float3(1,.26,.02)*fire*.68*exp(-d*1.8)+flame*float3(2.25,.79,.055));
    if((dist<.18 && y<3.02) || (y>.8 && dist<foliage))
    {
        if(y>3.74)return;
        float3 material=dist<.18 ? wood : leaves*(.7+.45*frac((y-.8)/.88));
        C+=T*(material*light+float3(.9,.21,.02)*flame);
        T=0;
    }
}
