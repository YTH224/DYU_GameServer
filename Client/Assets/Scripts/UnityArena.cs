using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace BattleArena
{
    public sealed class UnityArena : MonoBehaviour,IArenaView
    {
        GameManager game;
        Font face;
        readonly Dictionary<string,Texture2D> art=new Dictionary<string,Texture2D>();
        readonly Dictionary<int,GUIStyle> styles=new Dictionary<int,GUIStyle>();
        GUIStyle input;
        void Start()
        {
            Application.runInBackground=true;
            QualitySettings.vSyncCount=0; Application.targetFrameRate=45;
            face=Font.CreateDynamicFontFromOSFont(new[]{"Malgun Gothic","Segoe UI","Arial"},28);
            art["reef"]=Resources.Load<Texture2D>("Art/reef");
            for (int i=0;i<6;i++) art["fish"+i]=Resources.Load<Texture2D>("Art/fish"+i);
            game=new GameManager(this); game.StartGameClient();
        }
        void Update() => game?.TickGame();
        void OnDestroy() => game?.CloseGame();
        void OnGUI()
        {
            if (game==null) return;
            float s=Mathf.Min(Screen.width/1120f,Screen.height/680f);
            var old=GUI.matrix;
            GUI.matrix=Matrix4x4.TRS(new Vector3((Screen.width-1120*s)/2,(Screen.height-680*s)/2,0),Quaternion.identity,new Vector3(s,s,1));
            game.Draw(); GUI.matrix=old;
        }
        static Rect R(UiRect r)=>new Rect(r.x,r.y,r.width,r.height);
        static Color C(Rgba c)=>new Color(c.R,c.G,c.B,c.A);
        GUIStyle Style(int size,bool bold,TextAlign align)
        {
            int key=size*10+(bold?4:0)+(int)align;
            if (styles.TryGetValue(key,out var style)) return style;
            style=new GUIStyle(GUI.skin.label) {font=face,fontSize=size,fontStyle=bold?FontStyle.Bold:FontStyle.Normal,
                alignment=align==TextAlign.Center?TextAnchor.MiddleCenter:align==TextAlign.Right?TextAnchor.MiddleRight:TextAnchor.MiddleLeft,
                padding=new RectOffset(0,0,0,0),richText=false};
            style.normal.textColor=Color.white; styles[key]=style; return style;
        }
        public void Fill(UiRect r,Rgba c) { GUI.color=C(c); GUI.DrawTexture(R(r),Texture2D.whiteTexture); GUI.color=Color.white; }
        public void Circle(float x,float y,float rad,Rgba c)
        { GUI.color=C(c); GUI.DrawTexture(new Rect(x-rad,y-rad,2*rad,2*rad),SpriteFactory.Circle.texture); GUI.color=Color.white; }
        public void Label(UiRect r,string text,int size,Rgba c,bool bold,TextAlign align)
        { GUI.color=C(c); GUI.Label(R(r),text,Style(size,bold,align)); GUI.color=Color.white; }
        public void Image(string asset,UiRect r,bool mirrored,float opacity)
        {
            if (!art.TryGetValue(asset,out var t) || t==null) return;
            GUI.color=new Color(1,1,1,opacity);
            GUI.DrawTextureWithTexCoords(R(r),t,mirrored?new Rect(1,0,-1,1):new Rect(0,0,1,1)); GUI.color=Color.white;
        }
        public bool Hover(UiRect r)=>R(r).Contains(Event.current.mousePosition);
        public bool Click(UiRect r)=>GUI.Button(R(r),GUIContent.none,GUIStyle.none);
        public string Field(UiRect r,string title,string value,bool password)
        {
            if (input==null) { input=new GUIStyle(Style(17,false,TextAlign.Left)); input.padding=new RectOffset(12,8,2,2); }
            return password?GUI.PasswordField(R(r),value,'●',96,input):GUI.TextField(R(r),value,128,input);
        }
        public MoveInput Keys()=>new MoveInput((Input.GetKey(KeyCode.D)?1:0)-(Input.GetKey(KeyCode.A)?1:0),
                                               (Input.GetKey(KeyCode.W)?1:0)-(Input.GetKey(KeyCode.S)?1:0));
        public void Capture(string path)=>StartCoroutine(ReadFrame(path));
        IEnumerator ReadFrame(string path)
        {
            yield return new WaitForEndOfFrame();
            var t=new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
            t.ReadPixels(new Rect(0,0,Screen.width,Screen.height),0,0); t.Apply();
            File.WriteAllBytes(path,t.EncodeToPNG()); Destroy(t);
        }
        public void Log(string message)=>Debug.Log(message);
        public void Quit(int exitCode)=>Application.Quit(exitCode);
    }
}
