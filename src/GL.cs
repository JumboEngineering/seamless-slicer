// OpenGL (Version 1.1 aus Windows + Erweiterungen für Puffer im Grafikspeicher und Kantenglättung)
// direkt über P/Invoke – ohne Fremdbibliothek
using System;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows.Forms;

namespace SeamlessSlicer
{
    [SuppressUnmanagedCodeSecurity]
    static class GL
    {
        const string Lib = "opengl32.dll";

        public const uint COLOR_BUFFER_BIT = 0x4000, DEPTH_BUFFER_BIT = 0x0100;
        public const uint POINTS = 0, LINES = 1, LINE_LOOP = 2, LINE_STRIP = 3, TRIANGLES = 4, TRIANGLE_STRIP = 5, QUADS = 7;
        public const uint DEPTH_TEST = 0x0B71, LIGHTING = 0x0B50, LIGHT0 = 0x4000, LIGHT1 = 0x4001, COLOR_MATERIAL = 0x0B57;
        public const uint BLEND = 0x0BE2, TEXTURE_2D = 0x0DE1, CULL_FACE = 0x0B44, NORMALIZE = 0x0BA1, POLYGON_OFFSET_FILL = 0x8037;
        public const uint LINE_SMOOTH = 0x0B20, MULTISAMPLE = 0x809D, DITHER = 0x0BD0;
        public const uint LESS = 0x0201, LEQUAL = 0x0203;
        public const uint PROJECTION = 0x1701, MODELVIEW = 0x1700;
        public const uint AMBIENT = 0x1200, DIFFUSE = 0x1201, SPECULAR = 0x1202, POSITION = 0x1203, SHININESS = 0x1601, AMBIENT_AND_DIFFUSE = 0x1602;
        public const uint LIGHT_MODEL_AMBIENT = 0x0B53, LIGHT_MODEL_TWO_SIDE = 0x0B52, LIGHT_MODEL_LOCAL_VIEWER = 0x0B51;
        public const uint FRONT_AND_BACK = 0x0408, SMOOTH = 0x1D01;
        public const uint VERTEX_ARRAY = 0x8074, NORMAL_ARRAY = 0x8075, COLOR_ARRAY = 0x8076;
        public const uint BYTE = 0x1400, UNSIGNED_BYTE = 0x1401, UNSIGNED_INT = 0x1405, FLOAT = 0x1406;
        public const uint SRC_ALPHA = 0x0302, ONE_MINUS_SRC_ALPHA = 0x0303;
        public const uint TEXTURE_MIN_FILTER = 0x2801, TEXTURE_MAG_FILTER = 0x2800, TEXTURE_WRAP_S = 0x2802, TEXTURE_WRAP_T = 0x2803;
        public const int LINEAR = 0x2601, NEAREST = 0x2600, CLAMP = 0x2900;
        public const uint RGBA = 0x1908, RGB = 0x1907, BGRA_EXT = 0x80E1, RGBA8 = 0x8058;
        public const uint UNPACK_ALIGNMENT = 0x0CF5, PACK_ALIGNMENT = 0x0D05;
        public const uint VENDOR = 0x1F00, RENDERER = 0x1F01, VERSION = 0x1F02;
        public const uint ARRAY_BUFFER = 0x8892, ELEMENT_ARRAY_BUFFER = 0x8893, STATIC_DRAW = 0x88E4;
        public const uint BACK = 0x0405, NICEST = 0x1102, LINE_SMOOTH_HINT = 0x0C52;

        [DllImport(Lib, EntryPoint = "glClear")] public static extern void Clear(uint mask);
        [DllImport(Lib, EntryPoint = "glClearColor")] public static extern void ClearColor(float r, float g, float b, float a);
        [DllImport(Lib, EntryPoint = "glViewport")] public static extern void Viewport(int x, int y, int w, int h);
        [DllImport(Lib, EntryPoint = "glMatrixMode")] public static extern void MatrixMode(uint mode);
        [DllImport(Lib, EntryPoint = "glLoadIdentity")] public static extern void LoadIdentity();
        [DllImport(Lib, EntryPoint = "glLoadMatrixf")] public static extern void LoadMatrixf(float[] m);
        [DllImport(Lib, EntryPoint = "glOrtho")] public static extern void Ortho(double l, double r, double b, double t, double n, double f);
        [DllImport(Lib, EntryPoint = "glEnable")] public static extern void Enable(uint cap);
        [DllImport(Lib, EntryPoint = "glDisable")] public static extern void Disable(uint cap);
        [DllImport(Lib, EntryPoint = "glDepthFunc")] public static extern void DepthFunc(uint f);
        [DllImport(Lib, EntryPoint = "glDepthMask")] public static extern void DepthMask(byte flag);
        [DllImport(Lib, EntryPoint = "glShadeModel")] public static extern void ShadeModel(uint mode);
        [DllImport(Lib, EntryPoint = "glLightfv")] public static extern void Lightfv(uint light, uint pname, float[] v);
        [DllImport(Lib, EntryPoint = "glLightModelfv")] public static extern void LightModelfv(uint pname, float[] v);
        [DllImport(Lib, EntryPoint = "glLightModeli")] public static extern void LightModeli(uint pname, int v);
        [DllImport(Lib, EntryPoint = "glMaterialfv")] public static extern void Materialfv(uint face, uint pname, float[] v);
        [DllImport(Lib, EntryPoint = "glMaterialf")] public static extern void Materialf(uint face, uint pname, float v);
        [DllImport(Lib, EntryPoint = "glColorMaterial")] public static extern void ColorMaterial(uint face, uint mode);
        [DllImport(Lib, EntryPoint = "glColor4ub")] public static extern void Color4ub(byte r, byte g, byte b, byte a);
        [DllImport(Lib, EntryPoint = "glBegin")] public static extern void Begin(uint mode);
        [DllImport(Lib, EntryPoint = "glEnd")] public static extern void End();
        [DllImport(Lib, EntryPoint = "glVertex3f")] public static extern void Vertex3f(float x, float y, float z);
        [DllImport(Lib, EntryPoint = "glVertex2f")] public static extern void Vertex2f(float x, float y);
        [DllImport(Lib, EntryPoint = "glNormal3f")] public static extern void Normal3f(float x, float y, float z);
        [DllImport(Lib, EntryPoint = "glTexCoord2f")] public static extern void TexCoord2f(float s, float t);
        [DllImport(Lib, EntryPoint = "glLineWidth")] public static extern void LineWidth(float w);
        [DllImport(Lib, EntryPoint = "glBlendFunc")] public static extern void BlendFunc(uint s, uint d);
        [DllImport(Lib, EntryPoint = "glPolygonOffset")] public static extern void PolygonOffset(float factor, float units);
        [DllImport(Lib, EntryPoint = "glHint")] public static extern void Hint(uint target, uint mode);
        [DllImport(Lib, EntryPoint = "glEnableClientState")] public static extern void EnableClientState(uint a);
        [DllImport(Lib, EntryPoint = "glDisableClientState")] public static extern void DisableClientState(uint a);
        [DllImport(Lib, EntryPoint = "glVertexPointer")] public static extern void VertexPointer(int size, uint type, int stride, IntPtr p);
        [DllImport(Lib, EntryPoint = "glNormalPointer")] public static extern void NormalPointer(uint type, int stride, IntPtr p);
        [DllImport(Lib, EntryPoint = "glColorPointer")] public static extern void ColorPointer(int size, uint type, int stride, IntPtr p);
        [DllImport(Lib, EntryPoint = "glDrawElements")] public static extern void DrawElements(uint mode, int count, uint type, IntPtr indices);
        [DllImport(Lib, EntryPoint = "glGenTextures")] public static extern void GenTextures(int n, uint[] t);
        [DllImport(Lib, EntryPoint = "glDeleteTextures")] public static extern void DeleteTextures(int n, uint[] t);
        [DllImport(Lib, EntryPoint = "glBindTexture")] public static extern void BindTexture(uint target, uint t);
        [DllImport(Lib, EntryPoint = "glTexParameteri")] public static extern void TexParameteri(uint target, uint pname, int v);
        [DllImport(Lib, EntryPoint = "glTexImage2D")] public static extern void TexImage2D(uint target, int level, int internalFormat, int w, int h, int border, uint format, uint type, IntPtr data);
        [DllImport(Lib, EntryPoint = "glTexSubImage2D")] public static extern void TexSubImage2D(uint target, int level, int x, int y, int w, int h, uint format, uint type, IntPtr data);
        [DllImport(Lib, EntryPoint = "glPixelStorei")] public static extern void PixelStorei(uint pname, int v);
        [DllImport(Lib, EntryPoint = "glReadPixels")] public static extern void ReadPixels(int x, int y, int w, int h, uint format, uint type, IntPtr data);
        [DllImport(Lib, EntryPoint = "glReadBuffer")] public static extern void ReadBuffer(uint mode);
        [DllImport(Lib, EntryPoint = "glFinish")] public static extern void Finish();
        [DllImport(Lib, EntryPoint = "glGetError")] public static extern uint GetError();
        [DllImport(Lib, EntryPoint = "glGetString")] static extern IntPtr GetStringPtr(uint name);
        public static string GetString(uint name)
        {
            IntPtr p = GetStringPtr(name);
            return p == IntPtr.Zero ? "" : Marshal.PtrToStringAnsi(p);
        }

        // ---- WGL / GDI
        [DllImport(Lib)] public static extern IntPtr wglCreateContext(IntPtr hdc);
        [DllImport(Lib)] public static extern bool wglMakeCurrent(IntPtr hdc, IntPtr hglrc);
        [DllImport(Lib)] public static extern bool wglDeleteContext(IntPtr hglrc);
        [DllImport(Lib, CharSet = CharSet.Ansi)] static extern IntPtr wglGetProcAddress(string name);
        [DllImport("gdi32.dll")] public static extern int ChoosePixelFormat(IntPtr hdc, ref PIXELFORMATDESCRIPTOR pfd);
        [DllImport("gdi32.dll")] public static extern bool SetPixelFormat(IntPtr hdc, int format, ref PIXELFORMATDESCRIPTOR pfd);
        [DllImport("gdi32.dll")] public static extern int DescribePixelFormat(IntPtr hdc, int format, uint size, ref PIXELFORMATDESCRIPTOR pfd);
        [DllImport("gdi32.dll")] public static extern bool SwapBuffers(IntPtr hdc);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr LoadLibrary(string name);

        [StructLayout(LayoutKind.Sequential)]
        public struct PIXELFORMATDESCRIPTOR
        {
            public ushort nSize, nVersion; public uint dwFlags;
            public byte iPixelType, cColorBits, cRedBits, cRedShift, cGreenBits, cGreenShift, cBlueBits, cBlueShift,
                        cAlphaBits, cAlphaShift, cAccumBits, cAccumRedBits, cAccumGreenBits, cAccumBlueBits, cAccumAlphaBits,
                        cDepthBits, cStencilBits, cAuxBuffers;
            public sbyte iLayerType; public byte bReserved;
            public uint dwLayerMask, dwVisibleMask, dwDamageMask;
        }

        public static PIXELFORMATDESCRIPTOR BasicPfd()
        {
            return new PIXELFORMATDESCRIPTOR
            {
                nSize = (ushort)Marshal.SizeOf(typeof(PIXELFORMATDESCRIPTOR)), nVersion = 1,
                dwFlags = 0x4 | 0x20 | 0x1,          // DRAW_TO_WINDOW | SUPPORT_OPENGL | DOUBLEBUFFER
                iPixelType = 0, cColorBits = 32, cAlphaBits = 8, cDepthBits = 24, cStencilBits = 8, iLayerType = 0
            };
        }

        // ---- Erweiterungen (nur mit Grafiktreiber vorhanden)
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void GenBuffersD(int n, [Out] uint[] buffers);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void DeleteBuffersD(int n, uint[] buffers);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void BindBufferD(uint target, uint buffer);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate void BufferDataD(uint target, IntPtr size, IntPtr data, uint usage);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        public delegate int ChoosePixelFormatARBD(IntPtr hdc, int[] iAttribs, float[] fAttribs, uint maxFormats, [Out] int[] formats, out uint numFormats);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] public delegate int SwapIntervalD(int interval);

        public static GenBuffersD GenBuffers; public static DeleteBuffersD DeleteBuffers;
        public static BindBufferD BindBuffer; public static BufferDataD BufferData;

        public static T Proc<T>(string name) where T : class
        {
            IntPtr p = wglGetProcAddress(name);
            long v = p.ToInt64();
            if (v == 0 || v == 1 || v == 2 || v == 3 || v == -1) return null;
            return Marshal.GetDelegateForFunctionPointer(p, typeof(T)) as T;
        }

        /// <summary>Puffer-Funktionen laden (OpenGL 1.5 oder ARB_vertex_buffer_object). Kontext muss aktiv sein.</summary>
        public static bool LoadBufferFunctions()
        {
            GenBuffers = Proc<GenBuffersD>("glGenBuffers") ?? Proc<GenBuffersD>("glGenBuffersARB");
            DeleteBuffers = Proc<DeleteBuffersD>("glDeleteBuffers") ?? Proc<DeleteBuffersD>("glDeleteBuffersARB");
            BindBuffer = Proc<BindBufferD>("glBindBuffer") ?? Proc<BindBufferD>("glBindBufferARB");
            BufferData = Proc<BufferDataD>("glBufferData") ?? Proc<BufferDataD>("glBufferDataARB");
            return GenBuffers != null && DeleteBuffers != null && BindBuffer != null && BufferData != null;
        }

        /// <summary>Pixelformat mit Kantenglättung (Multisampling) suchen. Dafür braucht es einen vorläufigen
        /// Kontext auf einem Hilfsfenster (das Pixelformat eines Fensters lässt sich nur einmal setzen).
        /// 0 = nicht verfügbar.</summary>
        public static int ChooseMultisampleFormat(IntPtr hdcTarget, out int samples)
        {
            samples = 0;
            try
            {
                using (var helper = new Form())
                {
                    IntPtr h = helper.Handle, dc = GetDC(h);
                    try
                    {
                        var pfd = BasicPfd();
                        int f = ChoosePixelFormat(dc, ref pfd);
                        if (f == 0 || !SetPixelFormat(dc, f, ref pfd)) return 0;
                        IntPtr rc = wglCreateContext(dc);
                        if (rc == IntPtr.Zero) return 0;
                        try
                        {
                            if (!wglMakeCurrent(dc, rc)) return 0;
                            var choose = Proc<ChoosePixelFormatARBD>("wglChoosePixelFormatARB");
                            if (choose == null) return 0;
                            foreach (int ns in new[] { 8, 4, 2 })
                            {
                                int[] attr = {
                                    0x2001, 1,          // DRAW_TO_WINDOW
                                    0x2010, 1,          // SUPPORT_OPENGL
                                    0x2011, 1,          // DOUBLE_BUFFER
                                    0x2013, 0x202B,     // PIXEL_TYPE = RGBA
                                    0x2003, 0x2027,     // ACCELERATION = FULL
                                    0x2014, 24,         // COLOR_BITS
                                    0x201B, 8,          // ALPHA_BITS
                                    0x2022, 24,         // DEPTH_BITS
                                    0x2023, 8,          // STENCIL_BITS
                                    0x2041, 1,          // SAMPLE_BUFFERS
                                    0x2042, ns,         // SAMPLES
                                    0 };
                                var fmts = new int[1]; uint n;
                                if (choose(hdcTarget, attr, null, 1, fmts, out n) != 0 && n > 0 && fmts[0] > 0) { samples = ns; return fmts[0]; }
                            }
                            return 0;
                        }
                        finally { wglMakeCurrent(IntPtr.Zero, IntPtr.Zero); wglDeleteContext(rc); }
                    }
                    finally { ReleaseDC(h, dc); }
                }
            }
            catch { return 0; }
        }
    }
}
