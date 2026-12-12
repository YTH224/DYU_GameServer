using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BattleArena
{
    public sealed partial class GameManager
    {
        static float Clamp(float v,float lo,float hi) => Math.Max(lo,Math.Min(hi,v));
        static float Limit01(float v) => Clamp(v,0,1);
        const float CanvasW=1120, CanvasH=680;
        static readonly Rgba Ink=Rgba.Bytes(9,28,39,255), Panel=Rgba.Bytes(12,39,51,245),
            Paper=Rgba.Bytes(236,247,238,255), Mint=Rgba.Bytes(114,230,198,255), Dim=Rgba.Bytes(166,196,197,255),
            Rule=Rgba.Bytes(66,100,110,255), Amber=Rgba.Bytes(255,210,125,255);
        UiRect seaRect;

        void Text(UiRect r,string value,int size,Rgba color,bool bold=false,TextAlign align=TextAlign.Left)
            => view.Label(r,value??"",size,color,bold,align);
        void Box(UiRect r,Rgba color) => view.Fill(r,color);
        void Disc(float x,float y,float radius,Rgba color) => view.Circle(x,y,radius,color);
        bool Button(UiRect r,string s,bool accent=false,bool enabled=true)
        {
            bool over=view.Hover(r);
            Rgba bg=accent?(over?Rgba.Bytes(156,247,215,255):Mint):(over?Rgba.Bytes(48,84,96,255):Rgba.Bytes(31,63,76,255));
            Box(r,enabled?bg:Rgba.Bytes(34,54,63,255));
            bool hit=view.Click(r);
            Text(r,s,16,enabled?(accent?Ink:Paper):Dim,true,TextAlign.Center);
            return hit && enabled;
        }
        string Field(UiRect r,string title,string value,bool secret=false)
        {
            Text(new UiRect(r.x,r.y-24,r.width,22),title,13,Dim);
            Box(r,Rgba.Bytes(5,25,36,255)); Box(new UiRect(r.x,r.yMax-1,r.width,1),Rule);
            return view.Field(r,title,value,secret);
        }
        void FishArt(UiRect r,int color,bool left=false,float alpha=1)
            => view.Image("fish"+(Math.Abs(color)%6),r,left,alpha);

        public void Draw()
        {
            view.Image("reef",new UiRect(0,0,CanvasW,CanvasH),false,1);
            if (screen==ScreenState.Sea) DrawSea();
            else if (historyOpen) DrawHistory();
            else if (screen==ScreenState.Results) DrawResults();
            else DrawDock();
        }

        void Brand(string context)
        {
            Box(new UiRect(0,0,1120,60),Rgba.Bytes(6,26,38,244));
            FishArt(new UiRect(30,11,60,36),0);
            Text(new UiRect(92,7,160,44),"TIDEBITE",24,Paper,true);
            Box(new UiRect(249,20,1,20),Rule);
            Text(new UiRect(267,9,400,42),context,15,Dim);
            if (confirmedNick!="" && screen!=ScreenState.Login)
                Text(new UiRect(823,9,261,42),confirmedNick,16,Mint,true,TextAlign.Right);
        }

        void DrawDock()
        {
            Brand("물고기 게임");
            Text(new UiRect(55,83,550,34),"멀티플레이 아레나",18,Mint,true);
            Text(new UiRect(51,113,580,95),"TIDEBITE",79,Paper,true);
            Text(new UiRect(57,216,550,31),"먹이를 모아 몸집을 키우고, 상대 물고기의 점수를 흡수하세요.",17,Paper);
            float wave=(float)Math.Sin(Now*1.2f);
            FishArt(new UiRect(90,273+wave*4,410,235),0);
            FishArt(new UiRect(373,427-wave*4,164,95),1,true);
            Disc(474,335,10,Rgba.Bytes(243,190,112,130));
            Disc(474,335,5,Amber);
            Box(new UiRect(55,562,534,1),Rule);
            Text(new UiRect(55,574,531,34),"W  A  S  D     이동",16,Paper,true);
            Text(new UiRect(55,609,540,30),"서버가 이동, 아이템 획득과 물고기 간 충돌을 판정합니다.",14,Dim);
            Box(new UiRect(640,91,432,545),Panel);
            Box(new UiRect(640,91,432,3),Mint);
            switch(screen)
            {
                case ScreenState.Login:
                    Text(new UiRect(671,115,365,56),register?"회원가입":"로그인",36,Paper,true);
                    login=Field(new UiRect(673,216,364,42),"아이디",login);
                    password=Field(new UiRect(673,298,364,42),"비밀번호",password,true);
                    host=Field(new UiRect(673,380,364,38),"로그인 서버 주소",host);
                    if (Button(new UiRect(673,444,364,48),busy?"연결 중…":register?"계정 만들고 입장":"로그인",true,!busy)) Authenticate(register);
                    if (Button(new UiRect(673,504,364,40),register?"기존 계정으로 로그인":"새 계정 만들기",false,!busy))
                    { register=!register; status=register?"아이디 3~24자 · 비밀번호 8자 이상":""; }
                    break;
                case ScreenState.Nickname:
                    Text(new UiRect(671,125,365,58),"닉네임 설정",33,Paper,true);
                    Text(new UiRect(673,200,370,36),"경기와 순위표에서 사용할 이름입니다.",16,Dim);
                    nick=Field(new UiRect(673,287,364,45),"닉네임 · 2~12자",nick);
                    if (Button(new UiRect(673,354,364,44),"사용 가능 여부 확인"))
                        Send(new Request {Type="C2S_CheckNicknameReq",Nickname=nick.Trim()});
                    if (Button(new UiRect(673,416,364,49),"닉네임 확정",true,checkedNick!="" && checkedNick==nick.Trim()))
                        Send(new Request {Type="C2S_ConfirmNicknameReq",Nickname=nick.Trim()});
                    if (confirmedNick!="" && Button(new UiRect(673,484,364,40),"로비로")) { nick=confirmedNick; screen=ScreenState.Lobby; }
                    break;
                case ScreenState.Lobby:
                    Text(new UiRect(671,122,370,58),"플레이 로비",35,Paper,true);
                    Text(new UiRect(673,190,365,35),confirmedNick+" 님, 준비됐나요?",18,Dim);
                    if (Button(new UiRect(673,249,364,52),"빠른 매칭",true)) Send(new Request{Type="C2S_MatchMakingReq"});
                    target=Field(new UiRect(673,364,236,42),"진행 중인 방에 난입",target);
                    if (Button(new UiRect(917,364,120,42),"닉네임 난입",false,target.Trim()!=""))
                        Send(new Request{Type="C2S_DropInReq",PlayerName=target.Trim()});
                    if (Button(new UiRect(673,444,175,42),"내 전적")) { historyOpen=true; QueryHistory(0); }
                    if (Button(new UiRect(861,444,176,42),"닉네임 변경")) { screen=ScreenState.Nickname; checkedNick=""; status=""; }
                    if (Button(new UiRect(673,502,364,39),"로그아웃")) { confirmedNick=""; ResetLogin("로그아웃했습니다."); }
                    break;
                case ScreenState.Queue:
                    Text(new UiRect(671,133,370,58),"매칭 대기",35,Paper,true);
                    Text(new UiRect(673,224,364,90),queued+"  /  "+capacity,52,Mint,true);
                    Text(new UiRect(673,337,365,34),"시작 인원이 모이면 방에 입장합니다.",17,Dim);
                    if (Button(new UiRect(673,445,364,48),"매칭 취소")) Send(new Request{Type="C2S_CancelMatchReq"});
                    break;
            }
            Text(new UiRect(673,560,371,58),status,13,Amber);
        }

        Vector2 Map(float x,float y) => new Vector2(seaRect.x+x/worldW*seaRect.width,seaRect.yMax-y/worldH*seaRect.height);
        void DrawSea()
        {
            Brand("경기  /  "+room.Substring(0,Math.Min(6,room.Length)).ToUpperInvariant());
            Box(new UiRect(0,60,1120,620),Ink);
            float fit=Math.Min(849f/worldW,506f/worldH);
            seaRect=new UiRect(22+(849-worldW*fit)/2,122+(506-worldH*fit)/2,worldW*fit,worldH*fit);
            Text(new UiRect(25,70,410,41),phase=="Running"?"산호 해역":"경기 준비",24,Paper,true);
            Text(new UiRect(552,74,316,35),fish.Count+" / "+capacity+" 마리",15,Dim,false,TextAlign.Right);
            Box(new UiRect(seaRect.x-2,seaRect.y-2,seaRect.width+4,seaRect.height+4),Rule);
            view.Image("reef",seaRect,false,1);
            float unit=seaRect.width/worldW;
            foreach (var f in food.Values)
            {
                Vector2 p=Map(f.X,f.Y);
                float sz=Math.Max(2f,foodRadius*unit)*(1f+.1f*(float)Math.Sin(Now*2+f.Id));
                if (ripples.TryGetValue(f.Id,out float until) && until>Now) Disc(p.X,p.Y,sz+7,new Rgba(1,.89f,.53f,.22f));
                Disc(p.X,p.Y,sz+3,new Rgba(.72f,.62f,.27f,.28f));
                Disc(p.X,p.Y,sz,Amber); Disc(p.X-1.3f,p.Y-1.5f,sz*.38f,Paper);
            }
            foreach (var f in fish.Values.OrderBy(x=>x.Radius))
            {
                if (!f.Alive) continue;
                var pos=smooth.TryGetValue(f.Id,out var sm)?sm:new Vector2(f.X,f.Y);
                Vector2 p=Map(pos.X,pos.Y);
                float r=f.Radius*unit;
                if (f.Id==id)
                {
                    Disc(p.X,p.Y,r+2,new Rgba(.55f,.98f,.83f,.42f));
                    Disc(p.X,p.Y,r,new Rgba(.05f,.21f,.28f,.65f));
                }
                float bob=(float)Math.Sin(Now*3+f.Id)*.7f;
                bool left=facing.TryGetValue(f.Id,out int facingDir) && facingDir<0;
                FishArt(new UiRect(p.X-r*1.75f,p.Y-r+bob,r*3.5f,r*2),f.Id,left);
                var tag=new UiRect(Clamp(p.X-67,seaRect.x,seaRect.xMax-134),Clamp(p.Y-r-24,seaRect.y,seaRect.yMax-23),134,21);
                Text(new UiRect(tag.x+1,tag.y+1,134,21),f.Nickname+"  "+f.Score,12,Ink,true,TextAlign.Center);
                Text(tag,f.Nickname+"  "+f.Score,12,f.Id==id?Mint:Paper,true,TextAlign.Center);
            }
            var me=Me;
            if (phase=="Countdown") CenterNotice("준비",Math.Max(1,(int)Math.Ceiling((deadline-ServerNow)/1000f)).ToString());
            else if (me!=null && !me.Alive) CenterNotice("다시 태어나기까지",Math.Max(0,(int)Math.Ceiling((me.RespawnAt-ServerNow)/1000f))+"초");
            Text(new UiRect(26,638,300,26),"W A S D    이동",14,Dim,true);
            if (flashUntil>Now) Text(new UiRect(388,638,480,26),flash,16,Mint,true,TextAlign.Right);
            Box(new UiRect(890,81,211,548),Panel);
            Text(new UiRect(909,95,175,27),"남은 시간",13,Dim);
            int sec=Math.Max(0,(int)Math.Ceiling((deadline-ServerNow)/1000f));
            Text(new UiRect(906,121,178,59),phase=="Running"?$"{sec/60:00}:{sec%60:00}":"대기",43,Paper,true);
            Box(new UiRect(907,195,178,1),Rule);
            Text(new UiRect(909,209,175,24),"내 점수",13,Dim);
            Text(new UiRect(906,233,180,53),(me?.Score??0).ToString(),38,Mint,true);
            Text(new UiRect(910,288,175,21),"승리 목표   "+goal+" 점",13,Dim);
            Box(new UiRect(910,321,170,5),Rule);
            Box(new UiRect(910,321,170*Limit01((me?.Score??0)/(float)Math.Max(1,goal)),5),Mint);
            Text(new UiRect(909,348,180,36),"실시간 순위",19,Paper,true);
            int rank=0;
            var order=fish.Values.OrderByDescending(x=>x.Score);
            if (tieBreak=="kills-items-join") order=order.ThenByDescending(x=>x.Kills).ThenByDescending(x=>x.Items);
            foreach (var f in order.ThenBy(x=>x.JoinOrder).Take(5))
            {
                float y=395+rank*36;
                Text(new UiRect(908,y,22,26),(++rank).ToString("00"),12,Dim);
                Text(new UiRect(936,y,99,26),f.Nickname,14,f.Id==id?Mint:Paper);
                Text(new UiRect(1037,y,43,26),f.Score.ToString(),15,Paper,true,TextAlign.Right);
            }
        }

        void CenterNotice(string title,string body)
        {
            var r=new UiRect(seaRect.CenterX-136,seaRect.CenterY-62,272,124);
            Box(r,Rgba.Bytes(8,31,44,236));
            Text(new UiRect(r.x,r.y+13,272,28),title,18,Dim,false,TextAlign.Center);
            Text(new UiRect(r.x,r.y+40,272,70),body,49,Paper,true,TextAlign.Center);
        }

        void DrawResults()
        {
            Brand("경기 결과");
            Box(new UiRect(103,92,914,553),Panel);
            Text(new UiRect(145,116,810,37),endReason=="Score"?"목표 점수 달성":endReason=="Time"?"제한 시간 종료":"경기 종료",17,Mint,true);
            Text(new UiRect(142,157,823,72),winner+" 승리",43,Paper,true);
            Text(new UiRect(148,244,630,30),"최종 순위",18,Dim,true);
            Text(new UiRect(806,244,160,30),"점수",15,Dim,false,TextAlign.Right);
            int i=0;
            foreach (var row in places)
            {
                float y=284+i++*42;
                Box(new UiRect(147,y-1,820,1),Rule);
                Text(new UiRect(149,y+2,55,37),row.Rank.ToString("00"),18,Amber,true);
                Text(new UiRect(222,y+2,365,37),row.Nickname,18,row.Nickname==confirmedNick?Mint:Paper,true);
                Text(new UiRect(615,y+2,350,37),row.Score+" 점",19,Paper,true,TextAlign.Right);
            }
            string own=saved && ownResult!=null?$"내 기록   {ownResult.Rank}위  ·  처치 {ownResult.Kills}  ·  사망 {ownResult.Deaths}  ·  먹이 {ownResult.Items}  ·  최고 {ownResult.Peak}점":"경기 전적 저장 중…";
            Text(new UiRect(148,508,820,32),own,15,Dim);
            if (Button(new UiRect(148,557,395,48),"내 전적 보기")) { historyOpen=true; QueryHistory(0); }
            if (Button(new UiRect(558,557,409,48),"로비로 돌아가기",true)) { screen=ScreenState.Lobby; status=""; }
        }

        void DrawHistory()
        {
            Brand("내 전적");
            Box(new UiRect(63,87,994,553),Panel);
            Text(new UiRect(99,108,585,60),"경기 전적",35,Paper,true);
            if (Button(new UiRect(883,119,130,40),"닫기")) historyOpen=false;
            string[] heads={"경기 / 종료 시각","순위","점수","처치","사망","먹이","최고 점수"};
            float[] xs={0,311,411,511,596,681,778};
            for(int j=0;j<heads.Length;j++) Text(new UiRect(103+xs[j],188,145,28),heads[j],14,Dim,true);
            Box(new UiRect(102,225,905,1),Rule);
            if (history.Length==0) Text(new UiRect(103,286,870,40),"첫 경기를 마치면 전적이 여기에 표시됩니다.",18,Dim,false,TextAlign.Center);
            for(int i=0;i<history.Length;i++)
            {
                var r=history[i];
                string time=DateTime.TryParse(r.EndUtc,out var date)?date.ToLocalTime().ToString("MM/dd HH:mm"):"";
                string[] vals={"#"+r.Gid+"     "+time,r.Rank+"위",r.Score.ToString(),r.Kills.ToString(),r.Deaths.ToString(),r.Items.ToString(),r.Peak.ToString()};
                for(int j=0;j<vals.Length;j++) Text(new UiRect(103+xs[j],233+i*45,174,40),vals[j],16,j==1?Mint:Paper,j==1);
            }
            if (Button(new UiRect(103,562,154,40),"이전",false,page>0)) QueryHistory(page-1);
            Text(new UiRect(274,562,530,40),(page+1)+" 페이지",15,Dim,false,TextAlign.Center);
            if (Button(new UiRect(851,562,155,40),"다음",false,more)) QueryHistory(page+1);
        }
    }
}
