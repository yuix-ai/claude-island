// Motion blur ikut arah gerakan. Shader dicompile masa jalan guna d3dcompiler_47.dll (datang dengan Windows).
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace ClaudeIsland
{
    [ComImport, Guid("8BA5FB08-5195-40e2-AC58-0D989C3A0102"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ID3DBlob
    {
        [PreserveSig] IntPtr GetBufferPointer();
        [PreserveSig] IntPtr GetBufferSize();
    }

    class MotionBlur : ShaderEffect
    {
        const string Hlsl = @"
sampler2D img : register(s0);
float2 amount : register(c0);
float4 main(float2 uv : TEXCOORD) : COLOR
{
    float4 c = 0;
    for (int i = 0; i < 9; i++) c += tex2D(img, uv + amount * (i / 8.0 - 0.5));
    return c / 9;
}";

        [DllImport("d3dcompiler_47.dll")]
        static extern int D3DCompile(byte[] src, IntPtr size, string name, IntPtr defines, IntPtr include,
            string entry, string target, uint flags1, uint flags2, out ID3DBlob code, out ID3DBlob errors);

        static readonly PixelShader shader = Compile();

        public static readonly DependencyProperty InputProperty =
            ShaderEffect.RegisterPixelShaderSamplerProperty("Input", typeof(MotionBlur), 0);
        public static readonly DependencyProperty AmountProperty =
            DependencyProperty.Register("Amount", typeof(Point), typeof(MotionBlur),
                new UIPropertyMetadata(new Point(0, 0), PixelShaderConstantCallback(0)));

        // Panjang blur dalam unit UV (piksel / saiz elemen).
        public Point Amount
        {
            get { return (Point)GetValue(AmountProperty); }
            set { SetValue(AmountProperty, value); }
        }

        MotionBlur()
        {
            PixelShader = shader;
            UpdateShaderValue(InputProperty);
            UpdateShaderValue(AmountProperty);
        }

        // null kalau shader tak boleh dicompile: animasi jalan tanpa blur.
        public static MotionBlur Create() { return shader == null ? null : new MotionBlur(); }

        static PixelShader Compile()
        {
            try
            {
                var src = Encoding.ASCII.GetBytes(Hlsl);
                ID3DBlob code, errors;
                if (D3DCompile(src, new IntPtr(src.Length), "blur", IntPtr.Zero, IntPtr.Zero, "main", "ps_2_0", 0, 0, out code, out errors) < 0)
                    return null;
                var bytes = new byte[code.GetBufferSize().ToInt32()];
                Marshal.Copy(code.GetBufferPointer(), bytes, 0, bytes.Length);
                var ps = new PixelShader();
                ps.SetStreamSource(new MemoryStream(bytes));
                return ps;
            }
            catch (DllNotFoundException) { return null; }
        }
    }
}
