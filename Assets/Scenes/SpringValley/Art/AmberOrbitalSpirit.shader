Shader "DogLife/Spring Valley/Amber orbital spirit"
{
    Properties
    {
        _Ember ("Peach shadow", Color) = (.43,.235,.16,1)
        _Amber ("Apricot mist", Color) = (1,.655,.41,1)
        _Light ("Pale gold fibres", Color) = (1,.875,.665,1)
        _Motion ("Speed, strike, dash scatter, fade", Vector) = (0,0,0,0)
        _Glide ("Planar glide and dash heading (local X/Z)", Vector) = (0,0,0,1)
        _DashPath ("Travel from dash origin and gather phase", Vector) = (0,0,0,0)
        _StrikePath ("Local attack reach and return phase", Vector) = (0,0,0,1)
        _Response ("Charge, airborne, trailing displacement X/Z", Vector) = (0,0,0,0)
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
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            static const float TAU=6.2831853;
            float4 _Ember, _Amber, _Light, _Motion, _Response, _Glide, _DashPath, _StrikePath;

            struct Input {
                float4 vertex:POSITION;     // core sample or wisp lanes and branch index
                float4 strand:TEXCOORD0;    // stream phase, strand seed, width and length coordinate
                float2 style:TEXCOORD1;     // volume proxy, dust, mist, filaments, rising dust
            };
            struct Output {
                float4 pos:SV_POSITION;
                float4 mark:TEXCOORD0;
                float4 lighting:TEXCOORD1;
                float3 fieldPoint:TEXCOORD2;
                float3 cameraInField:TEXCOORD3;
                UNITY_FOG_COORDS(4)
            };

            float2 rotate(float2 p,float radians)
            {
                float sn,cs;sincos(radians,sn,cs);
                return float2(cs*p.x-sn*p.y,sn*p.x+cs*p.y);
            }

            // Stir the same material coordinates for both the discrete grains and their soft wakes.
            // Each shear leaves its rotation axis unchanged, so it can be inverted in the ray sample.
            float3 stir(float3 p,float t)
            {
                p.xz=rotate(p.xz,t*.17+.76*sin(p.y*3.1+t*.24));
                p.yz=rotate(p.yz,.52*sin(p.x*2.8-t*.22));
                p.xy=rotate(p.xy,.30*sin(t*.25));
                return p;
            }

            float3 unstir(float3 p,float t)
            {
                p.xy=rotate(p.xy,-.30*sin(t*.25));
                p.yz=rotate(p.yz,-.52*sin(p.x*2.8-t*.22));
                p.xz=rotate(p.xz,-t*.17-.76*sin(p.y*3.1+t*.24));
                return p;
            }

            float2 foldHeights(float2 xz,float t)
            {
                float x=xz.x,z=xz.y;
                float room=sqrt(saturate(1.-dot(xz,xz)));
                float first=.45*sin(3.65*x+1.8*z+.70*sin(3.*z-t*.26)+.32*sin(t*.32))+.24*z;
                float second=.28+.30*sin(3.4*z-1.2*x+.46*sin(t*.29))-.32*x;
                return float2(first,second)*room;
            }

            float turbulence(float3 p,float t)
            {
                return .5+.5*sin(5.*p.x-3.4*p.y+1.5*sin(p.z*4.2+t*.26)+.6*sin(t*.22));
            }

            float3 grainSite(float3 site,float seed,float t)
            {
                float scatter=frac(seed*619.73);
                float3 p;
                if(seed<.46) {
                    float radial=sqrt(saturate(.5+.5*site.y))*.985;
                    float2 disk=site.xz*rsqrt(max(.000001,dot(site.xz,site.xz)))*radial;
                    disk=rotate(disk,t*(seed<.32?.09:-.065));
                    float2 folds=foldHeights(disk,t);
                    p=float3(disk.x,(seed<.32?folds.x:folds.y)+(scatter-.5)*.11,disk.y);
                } else if(seed<.91) {
                    float depth=.894+.107*scatter-.028*turbulence(site,t);
                    p=site*depth;
                } else {
                    p=site*(.16+.81*pow(scatter,.40));
                }
                return stir(p,t);
            }

            // Particle sites and fog samples use the same local volumes. X is the character's left/right axis.
            static const float3 mistBounds = float3(1.57,1.69,1.38);
            float3 envelopeCentre() { return float3(.40*_Response.z,.06,.40*_Response.w); }

            float2 bodySection(float h)
            {
                float cheek = .19 + .95*smoothstep(.015,.47,h) - .14*smoothstep(.60,1.,h);
                return cheek * float2(1.,.80);
            }

            float3 bodyPoint(float3 p)
            {
                float h=saturate(.5+.5*p.y);
                float2 section=bodySection(h);
                float curl=.19*(1.-smoothstep(.015,.28,h));
                return float3(p.x*section.x,1.26*p.y-.015,p.z*section.y+curl);
            }

            float3 bodySource(float3 p)
            {
                float y=(p.y+.015)/1.26;
                float h=saturate(.5+.5*y);
                float2 section=bodySection(h);
                return float3(p.x/section.x,y,(p.z-.19*(1.-smoothstep(.015,.28,h)))/section.y);
            }

            // The two small arms hang from the cheeks and bob in phase.
            float3 armPoint(float3 p,float side,float sway)
            {
                return float3(side*(.985-.130*p.y+.022*sway+.205*p.x),
                              -.440+.385*p.y+.030*sway,.023+.196*p.z+.045*p.y);
            }

            float3 armSource(float3 p,float sway)
            {
                float y=(p.y+.440-.030*sway)/.385;
                return float3((abs(p.x)-.985+.130*y-.022*sway)/.205,y,(p.z-.023-.045*y)/.196);
            }

            // The crown curls in depth so its front silhouette remains centred.
            float3 crownPoint(float3 p)
            {
                float h=saturate(.5+.5*p.y);
                float width=lerp(.42,.055,h);
                return float3(p.x*width,1.15+.37*p.y,p.z*width*.82-.29*h*h);
            }

            float3 crownSource(float3 p)
            {
                float y=(p.y-1.15)/.37,h=saturate(.5+.5*y);
                float width=lerp(.42,.055,h);
                return float3(p.x/width,y,(p.z+.29*h*h)/(width*.82));
            }

            float2 driftAt(float y)
            {
                return _Response.zw*(.15+.68*smoothstep(-1.3,1.52,y));
            }

            // Scale the resting silhouette before movement, dash and strike displacement.
            static const float2 silhouetteScale = float2(.87, .92);

            float3 pose(float3 p)
            {
                p.xz=p.xz*silhouetteScale+driftAt(p.y);
                return p;
            }

            float3 grainPosition(float3 site,float seed,float t,out float life)
            {
                life=1.;
                float3 p;
                if(seed<.74) {
                    float layer=seed/.74;
                    float3 core=grainSite(site,layer,t);
                    if(layer>.56 && layer<.68) core*=float3(.54,.63,.54);
                    p=bodyPoint(core);
                } else if(seed<.934) {
                    float side=seed<.837 ? -1. : 1.;
                    float localSeed=frac((seed-.74)/.097);
                    float3 core=stir(site,t*.59)*lerp(.76,1.,sqrt(localSeed));
                    p=armPoint(core,side,sin(t*1.9));
                } else {
                    float3 core=stir(site,t*.72)*(.63+.37*frac(seed*173.45));
                    p=crownPoint(core);
                }
                return pose(p);
            }

            float4 dustVolume(float3 surface,float3 toEye,float t,float2 pixel)
            {
                float3 local=(surface-envelopeCentre())/mistBounds;
                float3 ray=toEye/mistBounds;
                float chord=2.*max(0.,dot(local,ray))/dot(ray,ray);
                float ds=chord/26.;
                float jitter=frac(dot(floor(pixel),float2(.75487766,.56984029)));
                float3 q=surface-toEye*ds*(.35+.30*jitter);
                float3 colour=0.;
                float transmission=1.;
                float sway=sin(t*1.9);
                [loop] for(int j=0;j<26;j++) {
                    float3 samplePos=q;
                    q-=toEye*ds;
                    samplePos.xz=(samplePos.xz-driftAt(samplePos.y))/silhouetteScale;
                    float3 source=bodySource(samplePos);
                    float3 arm=armSource(samplePos,sway);
                    float3 crown=crownSource(samplePos);
                    float r2=dot(source,source);
                    float limb=saturate(1.-dot(arm,arm));
                    float tuft=saturate(1.-dot(crown,crown));
                    if(r2>=1. && limb+tuft<=0.) continue;
                    float warmth=.68, density=0.;
                    if(r2<1.) {
                        float3 p=unstir(source,t);
                        float edge=1.-smoothstep(.73,1.,r2);
                        float2 delta=(p.y-foldHeights(p.xz,t))*float2(9.5,12.8);
                        float2 folds=exp2(-delta*delta);
                        float swirl=turbulence(p,t);
                        float sheets=folds.x*(.38+.58*swirl)+folds.y*(.28+.40*(1.-swirl));
                        float3 heartPos=source*float3(1.18,1.43,1.0)-float3(0.,.19,0.);
                        float core=exp2(-4.1*dot(heartPos,heartPos));
                        float lit=saturate(.48+.36*source.y+.27*dot(source,toEye));
                        density=edge*(.27+1.85*sheets+.17*swirl+1.98*core);
                        warmth=.20+.37*sheets+.19*swirl+.47*core+.16*lit;
                    }
                    density=max(density,3.05*limb+1.68*tuft);
                    float a=1.-exp2(-density*ds*1.443);
                    float3 tint=lerp(_Ember.rgb,_Amber.rgb,saturate(.32+.61*warmth));
                    tint=lerp(tint,_Light.rgb,.61*smoothstep(.54,1.,warmth)+.30*limb);
                    colour+=transmission*a*tint;
                    transmission*=1.-a;
                }
                float alpha=1.-transmission;
                return float4(colour/max(.0001,alpha),alpha);
            }

            // A pair of open currents wrap the cheeks and taper into the crest.
            float3 wisp(float phase,float3 lane,float seed,float fringe,float t,out float crest,out float life)
            {
                float u=frac(phase);
                float age=min(u/.84,(1.-u)/.16);
                float mid=sin(3.14159*age);
                float side=lane.z*2.-1.;
                float turn=.57+age*3.65+.24*sin(t*.65+age*4.)+.73*lane.y+.56*lane.x;
                float y=lerp(-.98,.99,age);
                float section=sqrt(saturate(1.-y*y));
                float spread=.92+.070*lane.x+.035*sin(7.*age-t+2.*lane.y)+.045*fringe;
                float3 p=bodyPoint(float3(side*cos(turn)*section*spread,y,sin(turn)*section*spread));
                p.y+=.022*lane.y*mid;
                crest=mid*(.65+.35*cos(6.*age-t*.8));
                life=smoothstep(.008,.16,u)*(1.-smoothstep(.65,.835,u));
                return pose(p);
            }

            // During a dash, each grain keeps its own site and is drawn back to it on recovery.
            float3 dashGrain(float3 site,float seed,float strandAge,float kind,float t,float scatter)
            {
                float2 heading=_Glide.zw;
                float travelled=length(_DashPath.xz);
                if(travelled>.035) heading=_DashPath.xz/travelled;
                float2 side=float2(-heading.y,heading.x);
                float variation=frac(seed*67.83);
                float distanceAlong=pow(seed,1.52);
                if(abs(kind-3.)<.1) distanceAlong=distanceAlong*.82+(.11+.07*variation)*strandAge;
                float spread=.09+.22*sin(3.14159*distanceAlong);
                float stream=floor(variation*3.);
                float curl=distanceAlong*6.9+stream*2.10+.35*sin(t*3.);
                float lateral=spread*(.71*sin(curl)+.90*(frac(seed*53.73)-.5));
                float vertical=spread*(.57*cos(curl)+.85*(frac(seed*103.19)-.5));
                float easing=scatter*(1.-.48*smoothstep(0.,.84,_DashPath.w)*(1.-distanceAlong));
                float3 flying=site*float3(.19,.24,.19)-_DashPath.xyz*distanceAlong;
                flying.xz+=side*lateral;
                flying.y+=vertical-.045;
                return lerp(site,flying,easing);
            }

            // Keep a root at the heart; folds, grains and strands shoot out along the latched attack vector.
            float3 coilGrain(float3 site,float seed,float gather)
            {
                float height=smoothstep(-.32,.82,site.y);
                float pull=gather*(.40+.60*smoothstep(.03,.77,gather+.18*seed));
                site.xz=rotate(site.xz,pull*(.27+.74*height));
                site.xz*=1.-.25*pull*height;
                site.y=lerp(site.y,-.085+(site.y+.085)*.40,pull*height);
                return site;
            }

            float3 strikeGrain(float3 site,float seed,float along,float kind,float t)
            {
                float3 reach=_StrikePath.xyz;
                float distanceToTip=length(reach);
                float3 axis=distanceToTip>.0001 ? reach/distanceToTip : float3(0,0,1);
                float3 reference=abs(axis.y)<.92 ? float3(0,1,0) : float3(1,0,0);
                float3 side=normalize(cross(reference,axis));
                float3 up=cross(axis,side);
                float lane=frac(seed*59.37);
                float fraction=pow(seed,.86);
                if(kind>2.5 && kind<3.5) fraction=saturate(.30+.70*seed-along*(.21+.24*lane));
                float returnPhase=max(0.,_StrikePath.w);
                float release=smoothstep(0.,.78,1.+min(0.,_StrikePath.w));
                float lead=smoothstep(.46,.92,seed);
                float pull=_Motion.y*lerp(.18+.82*lead,1.,release)*(1.-.43*returnPhase*(1.-fraction));
                float belly=sin(3.14159*fraction);
                float twist=2.1*floor(lane*3.)+fraction*4.0+.40*sin(t*3.2);
                float fan=belly*min(.16,.115*distanceToTip);
                float3 brushed=side*(sin(twist)+.64*(frac(seed*113.1)-.5))
                              +up*(.30+.72*cos(twist)+.57*(frac(seed*79.4)-.5));
                float3 stroke=float3(0,-.085,0)+reach*fraction+brushed*fan;
                stroke+=site*(.06+.20*(1.-fraction));
                // The free ends curl back while the centre is already taking shape again.
                stroke+=up*belly*.18*sin(returnPhase*3.14159);
                float3 departing=lerp(site*.36,site,release);
                return lerp(departing,stroke,pull);
            }

            Output vert(Input v)
            {
                Output o;
                float t=_Time.y;
                float seed=v.strand.y,side=v.strand.z,along=v.strand.w,kind=v.style.x;
                float radius=.623*(1.-.045*_Response.x+.012*sin(t*1.69));
                float3 centre=float3(0,1.035+.028*sin(t*1.85)+.035*_Response.y,0);
                float gather=_Response.x;
                centre.y-=.10*gather;
                float3 stretch=1.-gather*float3(.56,.64,.56);
                float3 p, previous;
                float crest=0, branch=0, streamLife=1;
                if(kind<1.5) {
                    float3 site=normalize(v.vertex.xyz);
                    if(kind>.5) {
                        float unusedLife;
                        p=radius*grainPosition(site,seed,t,crest);
                        previous=radius*grainPosition(site,seed,t-.085,unusedLife);
                    } else {
                        p=radius*(envelopeCentre()+mistBounds*site);
                        previous=p;
                    }
                } else {
                    branch=v.vertex.z;
                    float phase=v.strand.x+t*.149;
                    float fringe=0,unusedCrest,unusedLife;
                    if(kind>2.5 && kind<3.5) {
                        phase-=along*v.style.y/TAU;
                        fringe=smoothstep(.31,.96,seed)*smoothstep(.08,.83,along);
                    }
                    p=radius*wisp(phase,v.vertex.xyz,seed,fringe,t,crest,streamLife);
                    previous=radius*wisp(phase-.0018,v.vertex.xyz,seed,fringe,t,unusedCrest,unusedLife);
                }
                if(gather>.001 && kind>.5) {
                    p=coilGrain(p,seed,gather);
                    previous=coilGrain(previous,seed,gather);
                }
                float impulse=_Motion.y;
                if(impulse>.0001 && kind>.5 && abs(kind-2.)>.1) {
                    p=strikeGrain(p,seed,along,kind,t);
                    previous=strikeGrain(previous,seed,along,kind,t-.035);
                    previous-=_StrikePath.xyz*((.024+.046*frac(seed*47.11))*impulse);
                }
                float scatter=_Motion.z;
                if(scatter>.0001 && kind>.5 && abs(kind-2.)>.1) {
                    p=dashGrain(p,seed,along,kind,t,scatter);
                    previous=dashGrain(previous,seed,along,kind,t-.035,scatter);
                    float2 trail=_DashPath.xz;
                    float trailLength=length(trail);
                    trail=trailLength>.035 ? trail/trailLength : _Glide.zw;
                    previous.xz-=trail*(.033+.066*frac(seed*34.7))*scatter;
                }
                float3 eye=UnityObjectToViewPos(centre+p*stretch);
                float pixel=2.*max(.12,-eye.z)/(_ScreenParams.y*UNITY_MATRIX_P._m11);
                if(kind>.5 && abs(kind-2.)>.1) {
                    float2 delta=eye.xy-UnityObjectToViewPos(centre+previous*stretch).xy;
                    float2 axis=dot(delta,delta)>1.e-12 ? normalize(delta) : float2(1,0);
                    float2 sideways=float2(-axis.y,axis.x);
                    if(abs(kind-3.)<.1) {
                        float width=max(.00115+.00135*seed,.58*pixel);
                        eye.xy+=sideways*side*width;
                    } else {
                        float grain=max(.0017+.0038*seed*seed,.68*pixel);
                        if(kind<1.5) grain=max(.0028+.0051*frac(seed*41.27),.92*pixel);
                        float aspect=kind>3.5?1.95:1.21;
                        if(kind<1.5 && seed<.46) aspect+=.92*smoothstep(.34,1.,frac(seed*31.74));
                        float lengthAlong=grain*aspect;
                        if(kind<1.5 && seed>.934) {
                            float tail=clamp(length(delta)*1.35,.006,.041);
                            lengthAlong=max(lengthAlong,tail);
                            grain*=.81;
                        }
                        float stroke=clamp(length(delta)*.72,.007,.072);
                        lengthAlong=lerp(lengthAlong,max(lengthAlong,stroke),max(scatter,impulse*.65)*(.22+.68*frac(seed*52.8)));
                        eye.xy+=grain*sideways*side+axis*along*lengthAlong;
                    }
                }
                o.pos=mul(UNITY_MATRIX_P,float4(eye,1));
                o.mark=float4(side,along,seed,kind);
                o.cameraInField=(mul(unity_WorldToObject,float4(_WorldSpaceCameraPos,1)).xyz-centre)/(stretch*radius);
                o.fieldPoint=p/radius;
                o.lighting=float4(crest,branch,streamLife,0);
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }

            half4 frag(Output i):SV_Target
            {
                float kind=i.mark.w,side=i.mark.x,along=i.mark.y,seed=i.mark.z;
                float3 p=i.fieldPoint;
                float3 eye=normalize(i.cameraInField-p);
                float3 n=normalize(p);
                float facing=dot(n,eye);
                float3 ink;
                float alpha;
                if(kind<1.5) {
                    if(kind<.5) {
                        clip(dot((p-envelopeCentre())/(mistBounds*mistBounds),eye));
                        float4 vapour=dustVolume(p,eye,_Time.y,i.pos.xy);
                        ink=vapour.rgb;
                        alpha=vapour.a*(1.-.97*_Motion.z)*(1.-.86*_Motion.y)*(1.-.38*_Response.x);
                        ink=lerp(ink,_Light.rgb,.22*_Response.x);
                    } else {
                        float mask=1.-smoothstep(.06,1.,dot(i.mark.xy,i.mark.xy));
                        float depth=dot(p,eye);
                        float light=smoothstep(-.87,.82,depth);
                        float spark=frac(seed*47.19);
                        float mantle=step(.34,seed);
                        float grazing=mantle*pow(1.-saturate(abs(facing)),2.3);
                        float heat=saturate(.34+.38*light+.28*spark+.22*grazing);
                        ink=lerp(_Ember.rgb*1.14,_Amber.rgb,heat);
                        ink=lerp(ink,lerp(_Amber.rgb,_Light.rgb,.53),smoothstep(.69,1.,heat)*.84);
                        if(seed>.414 && seed<.504) ink=lerp(_Amber.rgb,_Light.rgb,.40+.50*spark);
                        if(seed>=.74 && seed<.934) ink=lerp(_Amber.rgb,_Light.rgb,.26+.55*spark);
                        alpha=(seed>=.74 && seed<.934 ? 1.28 : .98)*mask*i.lighting.x*saturate(.25+.47*light+.20*spark+.26*grazing);
                    }
                } else {
                    float visible=i.lighting.z*(.53+.47*smoothstep(-.65,.67,dot(p,eye)));
                    float front=smoothstep(-.5,.75,facing);
                    float crest=i.lighting.x;
                    float light=saturate(.24+.30*front+.30*crest+.21*seed-.055*i.lighting.y);
                    ink=lerp(_Amber.rgb,_Light.rgb,.30+.70*light);
                    ink+=float3(.017,.027,.031)*crest;
                    if(kind<2.5) {
                        ink=lerp(_Ember.rgb,_Amber.rgb,.47+.32*crest);
                        alpha=(1.-smoothstep(.13,1.,abs(side)))*(.085+.10*crest);
                    } else if(kind<3.5) {
                        float taper=smoothstep(0.,.14,along)*(1.-smoothstep(.74,1.,along));
                        float twine=.75+.25*sin(seed*67.+along*12.+.6*sin(along*21.+seed*27.));
                        alpha=(1.-smoothstep(.28,1.,abs(side)))*taper*twine*(.24+.30*crest+.17*front);
                    } else {
                        alpha=(1.-smoothstep(.07,1.,dot(i.mark.xy,i.mark.xy)))*(.28+.40*crest+.18*front);
                    }
                    alpha*=.53*visible;
                    if(kind<2.5) alpha*=(1.-_Motion.z)*(1.-.86*_Motion.y);
                }
                if(kind>.5 && abs(kind-2.)>.1) {
                    float heat=max(_Motion.z*(.25+.52*(1.-seed)),.32*_Response.x+.74*_Motion.y*seed);
                    ink=lerp(ink,_Light.rgb,heat);
                    alpha*=1.-.45*_Motion.z*seed;
                }
                half4 c=half4(ink,alpha*(1.-_Motion.w));
                UNITY_APPLY_FOG(i.fogCoord,c);
                return c;
            }
            ENDCG
        }
    }
}
