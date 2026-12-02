// 看板などの立体の文字（TextMesh）を描くシェーダー。
//
// Unity のフォントの材料（GUI/Text Shader）は画面の文字用で、手前に壁や山があっても、いつもいちばん上に描く
// （ZTest Always）。コースの中の看板に使うと、トンネルの天井や山を透けて文字が見えてしまう。
// これは、ふつうの物と同じく「手前に物があったら描かない」（ZTest LEqual）ようにしたもの。
// 色は「頂点の色（TextMesh の color）× _Color」、形はフォントの文字の画像の不透明度（a）から取る。
Shader "Mocer/WorldText"
{
    Properties
    {
        _MainTex ("Font Texture", 2D) = "white" {}
        _Color ("Text Color", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" }
        Lighting Off
        Cull Off        // 裏からも描く（看板の板が手前にあれば、そちらに隠れる）
        ZTest LEqual    // 手前に物があったら描かない
        ZWrite Off      // 半透明なので、奥行きは書かない
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _Color;

            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.color = v.color * _Color;
                o.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 col = i.color;
                col.a *= tex2D(_MainTex, i.texcoord).a; // 文字の形
                return col;
            }
            ENDCG
        }
    }
}
