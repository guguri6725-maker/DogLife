Shader "DogLife/Spring Valley/Amber particle membrane"
{
    Properties
    {
        [NoScaleOffset] _Flow ("Membrane positions over one cycle", 2DArray) = "" {}
        _Ember ("Dark ember", Color) = (.235,.054,.014,1)
        _Amber ("Burnished orange", Color) = (.94,.37,.095,1)
        _Light ("Lit copper edge", Color) = (1,.79,.43,1)
        _Motion ("Speed, strike, dash, fade", Vector) = (0,0,0,0)
        _Response ("Charge, airborne", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent+4" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.5
            #pragma require 2darray
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"

            UNITY_DECLARE_TEX2DARRAY(_Flow);
            float4 _Ember, _Amber, _Light, _Motion, _Response;

            struct Input {
                float4 vertex : POSITION;
                float2 site : TEXCOORD0;     // azimuth and distance from the attached pole
                float4 stroke : TEXCOORD1;  // cross section, length, seed, type
            };
            struct Interpolators {
                float4 position : SV_POSITION;
                float4 marker : TEXCOORD0;
                float4 shading : TEXCOORD1;
                float3 viewPosition : TEXCOORD2;
                UNITY_FOG_COORDS(3)
            };

            float4 framePair(float2 uv, float frame)
            {
                float index=floor(frame);
                float first=fmod(index,72.0);
                float2 texel=float2(uv.x+.5/128., (saturate(uv.y)*79.+.5)/80.);
                float4 a=UNITY_SAMPLE_TEX2DARRAY_LOD(_Flow,float3(texel,first),0);
                float4 b=UNITY_SAMPLE_TEX2DARRAY_LOD(_Flow,float3(texel,fmod(first+1.,72.)),0);
                return lerp(a,b,frac(frame));
            }

            float4 membrane(float2 uv, float frame)
            {
                float4 sample=framePair(uv,frame);
                if (uv.y>1.) {
                    float3 inside=framePair(float2(uv.x,.961),frame).xyz;
                    sample.xyz+=(sample.xyz-inside)*min(2.7,(uv.y-1.)/.039);
                }
                // Keep the free edge responsive while the centre travels with the controller.
                float edge=smoothstep(.35,1.,uv.y);
                float drift=(_Motion.x*.11+_Motion.z*.30)*(.28+edge);
                sample.z-=drift;
                sample.z=sample.z*(1.+.35*_Motion.y)+.18*_Motion.y*(1.-edge);
                sample.xy*=1.-.16*_Motion.y-.12*_Response.x;
                sample.y*=1.-.09*_Response.x+.045*_Response.y;
                sample.xyz*=.77;
                sample.y+=.99+.030*sin(frame*.08726646*2.)+.035*_Response.y;
                return sample;
            }

            float2 streamline(float2 uv, float seed, float age, float t)
            {
                float outer=smoothstep(.45,1.,uv.y);
                uv.x+=.032*sin(t*.73+seed*23.+uv.y*3.)+.018*sin(t*.46+uv.y*11.);
                uv.y+=.014*sin(t*.71+seed*33.)*(.2+.8*outer);
                // Threads follow neighbouring points in the moving sheet.
                float reach=(.035+.15*seed*seed)*(.50+.65*outer);
                uv.y-=age*reach;
                uv.x-=age*reach*(.16+.34*sin(uv.x*11.+t*.48+uv.y*2.));
                return uv;
            }

            // A plume shares the position, tangent and normal of the moving lip with its neighbours.
            // A slightly different release distance for each fibre feathers the ends of the fold.
            float4 fray(float2 site, float along, float seed, float t, float frame)
            {
                float u=site.x;
                float lip=.92+.060*sin(19.*u+2.*sin(12.*u-t*.4)+t*.5);
                float4 root=membrane(float2(u,lip),frame);
                float3 lower=membrane(float2(u,lip-.043),frame).xyz;
                float3 across=membrane(float2(u+.003,lip),frame).xyz-root.xyz;
                float3 travel=normalize(root.xyz-lower+float3(0,.0001,0));
                across=normalize(across+float3(.0001,0,0));
                float3 normal=normalize(cross(travel,across)+float3(0,.0001,0));
                float lane=6.28318*u;
                float swirl=sin(7.*lane+1.7*sin(3.*lane-t*.74)+t*.90);
                float fan=.30+.70*pow(.5+.5*cos(11.*lane+1.25*sin(4.*lane+t*.73)-t*.82),.76);
                float reach=along*site.y*(.18+.43*fan);
                float turn=reach*(3.6+2.8*swirl)+swirl*1.32;
                root.xyz+=reach*(travel*(1.-.48*reach)+across*(.52*sin(turn)+.28*swirl)+normal*(.63*cos(turn)+.48*reach));
                float tip=smoothstep(.35,1.,along);
                root.xyz+=reach*reach*(across*sin(8.0*turn+seed*1.35)+normal*cos(6.0*turn+seed*2.2))*.30;
                root.xyz+=tip*reach*(normal*sin(15.*reach+swirl*3.)-across*cos(14.*reach+swirl*3.))*.12;
                root.w=.55+.35*fan;
                return root;
            }

            Interpolators vert(Input v)
            {
                Interpolators o;
                float crossSection=v.stroke.x,age=v.stroke.y,seed=v.stroke.z,kind=v.stroke.w;
                float time=_Time.y;
                float frame=frac(time/9.6)*72.;
                float2 uv=v.site;
                if (kind>.5 && kind<1.5) uv=streamline(uv,seed,age,time);
                else if (kind>-.5 && kind<.5) uv=streamline(uv,seed,0,time);
                float4 data;
                if(kind>1.5) data=fray(v.site,age,seed,time,frame);
                else data=membrane(uv,frame);
                float3 eye=UnityObjectToViewPos(data.xyz);
                o.viewPosition=eye;
                float edgeFacing=0;
                if(kind>-.5) {
                    float2 adjacent=uv-float2(.0013+.001*sin(v.site.x*13.+time*.5),.004);
                    float3 previous;
                    if(kind>1.5) previous=fray(v.site,age-.024,seed,time,frame).xyz;
                    else previous=membrane(adjacent,frame).xyz;
                    float3 behind=UnityObjectToViewPos(previous);
                    float2 delta=eye.xy-behind.xy;
                    float lengthSq=dot(delta,delta);
                    float2 dir=lengthSq>1.e-10 ? delta*rsqrt(lengthSq) : float2(0,1);
                    float2 side=float2(-dir.y,dir.x);
                    float pixel=2.*max(.1,-eye.z)/(_ScreenParams.y*UNITY_MATRIX_P._m11);
                    if(kind>.5) {
                        float width=max(.00105+.00180*seed,.54*pixel)*(1.-.38*age);
                        eye.xy+=side*crossSection*width;
                    } else {
                        float radius=max(.00165+.0036*seed*seed,.62*pixel);
                        eye.xy+=radius*(dir*age*(1.00+.64*seed)+side*crossSection);
                    }
                    float3 centerVS=UnityObjectToViewPos(float3(0,.99,0));
                    float3 fromCenter=eye-centerVS;
                    edgeFacing=dot(normalize(fromCenter+float3(0,.0001,0)),normalize(-eye));
                }
                o.position=mul(UNITY_MATRIX_P,float4(eye,1));
                o.marker=float4(crossSection,age,seed,kind);
                o.shading=float4(data.w,edgeFacing,uv.y,uv.x);
                UNITY_TRANSFER_FOG(o,o.position);
                return o;
            }

            half4 frag(Interpolators i):SV_Target
            {
                float seed=i.marker.z,kind=i.marker.w,weight=i.shading.x;
                float3 tint;
                float alpha;
                if(kind<-.5) {
                    float3 d=cross(ddx(i.viewPosition),ddy(i.viewPosition));
                    float facing=saturate(abs(dot(d,normalize(-i.viewPosition)))*rsqrt(max(1.e-18,dot(d,d))));
                    float rim=pow(1.-facing,2.6);
                    float weave=.5+.5*sin(i.shading.w*791.3+17.*sin(i.shading.z*15.+i.shading.w*36.));
                    float velvet=smoothstep(.2,.81,weight);
                    tint=lerp(_Ember.rgb*.27,_Amber.rgb,.018+.06*velvet+.30*rim);
                    alpha=(.26+.21*(1.-velvet)+.10*rim)*(1.-.97*smoothstep(.42,.95,i.shading.z));
                    tint+=_Light.rgb*(rim*rim*.19+weave*.009)*velvet;
                    // Subpixel grains give overlapping folds a soft density rather than a polished surface.
                    float2 field=float2(i.shading.w*411.+sin(i.shading.z*16.+i.shading.w*12.)*3.,
                                        i.shading.z*164.+sin(i.shading.w*40.)*.85);
                    float2 cell=floor(field);
                    float3 h=frac(float3(cell.xyx)*float3(.1031,.1030,.0973));
                    h+=dot(h,h.yzx+33.33);
                    float2 jitter=frac((h.xx+h.yz)*h.zy)*.64+.18;
                    float dist=length(frac(field)-jitter);
                    float footprint=max(length(ddx(field)),length(ddy(field)));
                    float dust=1.-smoothstep(.08,.29+min(.20,footprint*.11),dist);
                    dust=lerp(dust,.15,smoothstep(.75,2.0,footprint));
                    tint+=lerp(_Amber.rgb,_Light.rgb,.4)*dust*(.18+.48*rim+.20*weight);
                    alpha+=dust*(.08+.15*rim)*(1.-smoothstep(.68,.99,i.shading.z));
                } else {
                    float front=smoothstep(-.54,.60,i.shading.y);
                    float rim=pow(1.-saturate(abs(i.shading.y)),1.65);
                    float bright=saturate(.43*weight+.35*rim+.24*front+.19*seed+.12*step(.5,kind));
                    tint=lerp(_Ember.rgb,_Amber.rgb,smoothstep(.16,.67,bright));
                    tint=lerp(tint,_Light.rgb,smoothstep(.49,.94,bright)*(.72+.28*seed));
                    alpha=(.35+.52*front+.22*rim)*(.46+.54*weight);
                    if(kind>.5) {
                        alpha*=saturate(1.-abs(i.marker.x)*.91)*sin(3.14159*(.025+.95*i.marker.y))*(.82+.50*seed);
                        if(kind>1.5) alpha*=.62+.38*smoothstep(-.6,.7,sin(seed*91.+i.marker.y*15.+2.*sin(i.shading.w*87.)));
                    } else {
                        float r=dot(i.marker.xy,i.marker.xy);
                        alpha*=1.-smoothstep(.13,1.04,r);
                    }
                }
                half4 c=half4(tint,alpha*(1.-_Motion.w));
                UNITY_APPLY_FOG(i.fogCoord,c);
                return c;
            }
            ENDCG
        }
    }
}
