Shader "Arkeum/UI/RiverNight"
{
    Properties
    {
        [PerRendererData] _MainTex ("River", 2D) = "white" {}
        _Seconds ("Time", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _Seconds;
            struct Vertex { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            Vertex vert(appdata_full v)
            {
                Vertex o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                o.color = v.color;
                return o;
            }

            float hash(float2 p)
            {
                float3 q = frac(p.xyx * float3(.1031,.1030,.0973));
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }

            float noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f*f*(3-2*f);
                return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),
                            lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);
            }

            half4 frag(Vertex v) : SV_Target
            {
                // Coordinates in the original River.png, measured from the top left.
                float2 size = float2(941,1672);
                float2 p = float2(v.uv.x,1-v.uv.y)*size;
                float t = _Seconds;
                float2 uv = v.uv;
                float2 d = p - float2(843,674);
                float2 lamp = d;
                if (abs(d.x)<44 && d.y>0 && d.y<132)
                {
                    float a = .038*sin(t*2.15)+.012*sin(t*3.33);
                    float s,c;
                    sincos(a,s,c);
                    lamp = float2(c*d.x+s*d.y,c*d.y-s*d.x);
                    float edge = (1-smoothstep(32,44,abs(d.x))) *
                        smoothstep(0,12,d.y)*(1-smoothstep(111,132,d.y));
                    uv += (lamp-d)*edge*float2(1,-1)/size;
                }
                half4 col = tex2D(_MainTex,uv);
                if (p.y>595 && p.y<784 && p.x<887)
                {
                    float2 q = p - float2(0,651);
                    float farMist = noise(float2((p.x-t*8)/136,q.y/23));
                    float nearMist = noise(float2((p.x-t*16)/81, q.y/14+17));
                    float fog = (1-smoothstep(0,53,abs(q.y+7))) * farMist * .24
                        + (1-smoothstep(0,65,abs(q.y-50+farMist*22))) * nearMist * .22;
                    fog *= 1-smoothstep(735,834,p.x);
                    col.rgb = lerp(col.rgb, GammaToLinearSpace(half3(.59,.73,.76)), fog);
                }
                if (abs(d.x)<108 && abs(d.y-65)<106)
                {
                    float pulse = .07*sin(4.9*t)+.035*sin(9.2*t)+.07*sin(2.12*t);
                    float2 r = (lamp-float2(0,65))/float2(94,102);
                    col.rgb *= 1 + pulse * saturate(1-dot(r,r));
                }
                return col*v.color;
            }
            ENDCG
        }
    }
}

