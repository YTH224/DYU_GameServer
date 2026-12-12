namespace BattleArena
{
    public enum TextAlign { Left,Center,Right }
    public readonly struct UiRect
    {
        public readonly float x,y,width,height;
        public UiRect(float x,float y,float width,float height) {this.x=x;this.y=y;this.width=width;this.height=height;}
        public float xMax => x+width;
        public float yMax => y+height;
        public float CenterX => x+width/2;
        public float CenterY => y+height/2;
        public bool Contains(float px,float py) => px>=x && px<xMax && py>=y && py<yMax;
    }
    public readonly struct Rgba
    {
        public readonly float R,G,B,A;
        public Rgba(float r,float g,float b,float a) {R=r;G=g;B=b;A=a;}
        public static Rgba Bytes(byte r,byte g,byte b,byte a) => new Rgba(r/255f,g/255f,b/255f,a/255f);
    }
    public readonly struct MoveInput
    {
        public readonly int X,Y;
        public MoveInput(int x,int y) {X=x;Y=y;}
    }
    public interface IArenaView
    {
        void Fill(UiRect rect,Rgba color);
        void Circle(float x,float y,float radius,Rgba color);
        void Label(UiRect rect,string text,int size,Rgba color,bool bold,TextAlign align);
        void Image(string asset,UiRect rect,bool mirrored,float opacity);
        bool Hover(UiRect rect);
        bool Click(UiRect rect);
        string Field(UiRect rect,string title,string value,bool password);
        MoveInput Keys();
        void Capture(string path);
        void Log(string message);
        void Quit(int exitCode);
    }

    public static class WireCodec
    {
#if UNITY_5_3_OR_NEWER
        public static string Encode<T>(T obj,bool pretty=false) => UnityEngine.JsonUtility.ToJson(obj,pretty);
        public static T Decode<T>(string json) => UnityEngine.JsonUtility.FromJson<T>(json);
#else
        static readonly System.Text.Json.JsonSerializerOptions compact=new System.Text.Json.JsonSerializerOptions {IncludeFields=true};
        static readonly System.Text.Json.JsonSerializerOptions formatted=new System.Text.Json.JsonSerializerOptions {IncludeFields=true,WriteIndented=true};
        public static string Encode<T>(T obj,bool pretty=false) => System.Text.Json.JsonSerializer.Serialize(obj,pretty?formatted:compact);
        public static T Decode<T>(string json) => System.Text.Json.JsonSerializer.Deserialize<T>(json,compact);
#endif
    }
}
