using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using DynamicIsland.Services;

namespace DynamicIsland.Views;

/// <summary>
/// Localized spherical fisheye dome + chromatic dispersion GPU pixel shader (ps_3_0) for Lens mode.
/// Compiles via Windows' built-in d3dcompiler_47.dll with zero WebGL/WebView2 overhead.
/// </summary>
public sealed class FisheyeEffect : ShaderEffect
{
    private const string Hlsl = @"
sampler2D input : register(s0);
float centerScale : register(c0);
float bulge : register(c1);
float disp : register(c2);
float centerX : register(c3);
float centerY : register(c4);

float2 fisheyeUv(float2 uv, float b)
{
    float2 p = uv - float2(centerX, centerY);
    float2 q = float2(p.x / 0.28, p.y / 0.32);
    float d2 = dot(q, q);
    float f = centerScale + b * (d2 / (0.26 + d2));
    return float2(0.5, 0.48) + p * f;
}

float4 sampleSafe(float2 uv, float4 bg)
{
    if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0) return bg;
    return tex2D(input, uv);
}

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float4 bg = tex2D(input, float2(0.01, 0.01));
    float2 p = uv - float2(centerX, centerY);
    float2 q = float2(p.x / 0.28, p.y / 0.32);
    float d2 = dot(q, q);
    float dd = disp * (d2 / (0.35 + d2));
    float4 g = sampleSafe(fisheyeUv(uv, bulge), bg);
    float4 r = sampleSafe(fisheyeUv(uv, bulge + dd), bg);
    float4 b = sampleSafe(fisheyeUv(uv, bulge - dd), bg);
    return float4(r.r, g.g, b.b, 1.0);
}";

    private static PixelShader? _shader;
    private static bool _tried;

    public static readonly DependencyProperty InputProperty =
        RegisterPixelShaderSamplerProperty("Input", typeof(FisheyeEffect), 0);

    public static readonly DependencyProperty CenterScaleProperty =
        DependencyProperty.Register(nameof(CenterScale), typeof(double), typeof(FisheyeEffect),
            new UIPropertyMetadata(0.56, PixelShaderConstantCallback(0)));

    public static readonly DependencyProperty BulgeProperty =
        DependencyProperty.Register(nameof(Bulge), typeof(double), typeof(FisheyeEffect),
            new UIPropertyMetadata(0.78, PixelShaderConstantCallback(1)));

    public static readonly DependencyProperty DispersionProperty =
        DependencyProperty.Register(nameof(Dispersion), typeof(double), typeof(FisheyeEffect),
            new UIPropertyMetadata(0.024, PixelShaderConstantCallback(2)));

    public static readonly DependencyProperty CenterXProperty =
        DependencyProperty.Register(nameof(CenterX), typeof(double), typeof(FisheyeEffect),
            new UIPropertyMetadata(0.5, PixelShaderConstantCallback(3)));

    public static readonly DependencyProperty CenterYProperty =
        DependencyProperty.Register(nameof(CenterY), typeof(double), typeof(FisheyeEffect),
            new UIPropertyMetadata(0.48, PixelShaderConstantCallback(4)));

    public Brush Input { get => (Brush)GetValue(InputProperty); set => SetValue(InputProperty, value); }
    public double CenterScale { get => (double)GetValue(CenterScaleProperty); set => SetValue(CenterScaleProperty, value); }
    public double Bulge { get => (double)GetValue(BulgeProperty); set => SetValue(BulgeProperty, value); }
    public double Dispersion { get => (double)GetValue(DispersionProperty); set => SetValue(DispersionProperty, value); }
    public double CenterX { get => (double)GetValue(CenterXProperty); set => SetValue(CenterXProperty, value); }
    public double CenterY { get => (double)GetValue(CenterYProperty); set => SetValue(CenterYProperty, value); }

    private FisheyeEffect(PixelShader shader)
    {
        PixelShader = shader;
        UpdateShaderValue(InputProperty);
        UpdateShaderValue(CenterScaleProperty);
        UpdateShaderValue(BulgeProperty);
        UpdateShaderValue(DispersionProperty);
        UpdateShaderValue(CenterXProperty);
        UpdateShaderValue(CenterYProperty);
    }

    public static FisheyeEffect? TryCreate()
    {
        if (!_tried)
        {
            _tried = true;
            try
            {
                var bytes = ChromaticEffect.Compile(Hlsl, "main", "ps_3_0");
                var ps = new PixelShader();
                ps.SetStreamSource(new MemoryStream(bytes));
                _shader = ps;
            }
            catch (Exception e)
            {
                Log.Write("fisheye shader: " + e.Message);
            }
        }
        return _shader == null ? null : new FisheyeEffect(_shader);
    }
}
