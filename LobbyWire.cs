using System;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Web.Script.Serialization;

namespace Next {
internal sealed class Standing {
    public string lastTechnical {get;set;}
    public bool lastWon {get;set;}
    public string country {get;set;}
    public string name {get;set;}
    public int wins {get;set;}
    public int losses {get;set;}
    public int lobbyWins {get;set;}
    public int lobbyLosses {get;set;}
    public int legacyCount {get;set;}
    public int elo {get;set;}
    public int rank {get;set;}
    public bool me {get;set;}
}
internal sealed class ContactRow {
    public string id {get;set;}
    public string name {get;set;}
    public string alias {get;set;}
    public int avatar {get;set;}=-1;
    public string relation {get;set;}
    public int unread {get;set;}
    public long latest {get;set;}
    public bool hasChat {get;set;}
}
internal sealed class DirectLine {
    public long id {get;set;}
    public long ts {get;set;}
    public bool own {get;set;}
    public string text {get;set;}
}
internal sealed class Conversation {
    public string id {get;set;}
    public bool more {get;set;}
    public DirectLine[] messages {get;set;}
}
internal sealed class RemoteReplay {
    public bool pending {get;set;}
    public string error {get;set;}
    internal static bool ValidId(string id){
        if(id==null||id.Length!=32)return false;
        foreach(char c in id)if(Hex(c)<0)return false;
        return true;
    }
    static int Hex(char c)=>c>='0'&&c<='9'?c-'0':c>='a'&&c<='f'?c-'a'+10:-1;
    internal void Append(MemoryStream output,RemoteReplay first){
        if(total<70||total>2097152||offset!=output.Length||string.IsNullOrEmpty(data)||
            data.Length>65536||(data.Length&1)!=0||offset+data.Length/2>total||
            first.id!=id||first.p1!=p1||first.p2!=p2||first.start!=start||first.end!=end||
            first.played!=played||first.round!=round||first.total!=total||first.sha256!=sha256||
            first.winner!=winner)throw new InvalidDataException();
        var bytes=new byte[data.Length/2];
        for(int i=0;i<bytes.Length;i++){
            int high=Hex(data[2*i]),low=Hex(data[2*i+1]);
            if(high<0||low<0)throw new InvalidDataException();
            bytes[i]=(byte)(high*16+low);
        }
        output.Write(bytes,0,bytes.Length);
    }
    public string id {get;set;}
    public int offset {get;set;}
    public int total {get;set;}
    public string data {get;set;}
    public string sha256 {get;set;}
    public string p1 {get;set;}
    public string p2 {get;set;}
    public int winner {get;set;}
    public int round {get;set;}
    public int start {get;set;}
    public int end {get;set;}
    public long played {get;set;}
}
internal sealed class FighterRow {
    public string mode {get;set;}
    public int fighter {get;set;}
    public int wins {get;set;}
    public int losses {get;set;}
    public int vsWins {get;set;}
    public int vsLosses {get;set;}
}
internal sealed class BattleEntry {
    public int? beforeElo {get;set;}
    public int? afterElo {get;set;}
    public int? fighter {get;set;}
    public int? rival {get;set;}
    public bool technical {get;set;}
    public string mode {get;set;}
    public int? delta {get;set;}
    public string replay {get;set;}
    public string opponent {get;set;}
    public bool won {get;set;}
    public long played {get;set;}
    public int round {get;set;}
}
internal sealed class PlayerPage {
    public FighterRow[] fighterRows {get;set;}
    public int rankedExits {get;set;}
    public bool frequentExits {get;set;}
    public string accountId {get;set;}
    public string id {get;set;}
    public int offset {get;set;}
    public bool more {get;set;}
    public BattleEntry[] history {get;set;}
}
internal sealed class PresenceRow {
    public string accountId {get;set;}
    public string link {get;set;}
    public int? lobbyMs {get;set;}
    public int? geoMs {get;set;}
    public PeerReading quality {get;set;}
    public string country {get;set;}
    public int avatar {get;set;}=-1;
    public int rank {get;set;}
    public int wins {get;set;}
    public int losses {get;set;}
    public int lobbyWins {get;set;}
    public int lobbyLosses {get;set;}
    public int legacyCount {get;set;}
    public int elo {get;set;}
    public string id {get;set;}
    public string name {get;set;}
    public string status {get;set;}
}
internal sealed class Space {
    public string id {get;set;}
    public string name {get;set;}
    public bool locked {get;set;}
    public string code {get;set;}
    public string owner {get;set;}
    public int capacity {get;set;}
    public int playing {get;set;}
    public string[] members {get;set;}
}
internal sealed class ChatLine {
    public string country {get;set;}
    public int? elo {get;set;}
    public int avatar {get;set;}=-1;
    public long id {get;set;}
    public long ts {get;set;}
    public string text {get;set;}
    public string name {get;set;}
}
internal sealed class MatchOffer {
    public string tournament {get;set;}
    public int target {get;set;}
    public int tourMatch {get;set;}
    public string tourName {get;set;}
    public int baseLeft {get;set;}
    public int baseRight {get;set;}
    public bool armed {get;set;}
    public int grace {get;set;}
    public int missing {get;set;}
    public int technical {get;set;}
    public bool setDone {get;set;}
    public bool endReason {get;set;}
    public int setLeft {get;set;}
    public int setRight {get;set;}
    public bool matched {get;set;}
    public int ping {get;set;}
    public int? geoMs {get;set;}
    public PeerReading quality {get;set;}
    public int ownScore {get;set;}
    public int peerScore {get;set;}
    public int winner {get;set;}
    public bool scored {get;set;}
    public string id {get;set;}
    public string peer {get;set;}
    public string name {get;set;}
    public string phase {get;set;}
    public string code {get;set;}
    public bool joined {get;set;}
    public int round {get;set;}
    public bool rematch {get;set;}
    public bool peerRematch {get;set;}
    public int rematchSeconds {get;set;}
    public int seconds {get;set;}
    public int table {get;set;}
}
internal sealed class BroadcastState {
    public string tournament {get;set;}
    public int target {get;set;}
    public int tourMatch {get;set;}
    public string tourName {get;set;}
    public int baseLeft {get;set;}
    public int baseRight {get;set;}
    public int startFrame {get;set;}
    public int gameNumber {get;set;}
    public int leftWins {get;set;}
    public int rightWins {get;set;}
    public string stream {get;set;}
    public int table {get;set;}
    public int frames {get;set;}
    public int offset {get;set;}
    public string data {get;set;}
}
internal sealed class PingProbe {
    public string id {get;set;}
    public int side {get;set;}
}
// Public display data only. No stream key, room code or duel credential.
internal sealed class LiveMatch {
    public string tournament {get;set;}
    public int target {get;set;}
    public int tourMatch {get;set;}
    public string tourName {get;set;}
    public int baseLeft {get;set;}
    public int baseRight {get;set;}
    public string id {get;set;}
    public string space {get;set;}
    public string left {get;set;}
    public string right {get;set;}
    public int leftWins {get;set;}
    public int rightWins {get;set;}
    public bool matched {get;set;}
    public bool live {get;set;}
    public int table {get;set;}
    public int watchers {get;set;}
    public bool finished {get;set;}
}
internal sealed class LobbyState {
    public int artNext {get;set;}=-1;
    public string artHash {get;set;}="";
    public string artData {get;set;}="";
    public int tourVersion {get;set;}
    public TourEvent[] events {get;set;}
    public TourEvent tourney {get;set;}
    public TourHistory[] tourHistory {get;set;}
    public TourCall tourCall {get;set;}
    public LiveMatch[] liveMatches {get;set;}
    public bool directWatch {get;set;}
    public bool fighterPairs {get;set;}
    public bool pairLimit {get;set;}
    public string accountId {get;set;}
    public int[] avatarWins {get;set;}
    public int searchEloGap {get;set;}
    public int searchMaxPing {get;set;}
    public int searchExpandIn {get;set;}
    public int lastPing {get;set;}=-1;
    public int? lastGeoMs {get;set;}
    public PingProbe probe {get;set;}
    public Space space {get;set;}
    public ChatLine[] spaceMessages {get;set;}
    public bool searching {get;set;}
    public int? searchingCount {get;set;}
    public int playingCount {get;set;}
    public int searchSeconds {get;set;}
    public Space[] spaces {get;set;}
    public ContactRow[] contacts {get;set;}
    public Conversation conversation {get;set;}
    public RemoteReplay peerChunk {get;set;}
    public PlayerPage profile {get;set;}
    public Standing[] ranking {get;set;}
    public Standing meStats {get;set;}
    public bool testBoard {get;set;}
    public BroadcastState watch {get;set;}
    public int cursor {get;set;}
    public bool viewerOnly {get;set;}
    public string self {get;set;}
    public string error {get;set;}
    public string notice {get;set;}
    public ArcadeTable[] tables {get;set;}
    public PresenceRow[] players {get;set;}
    public ChatLine[] messages {get;set;}
    public MatchOffer duel {get;set;}
}
// One CLI child per window. It holds the signing key and reuses the HTTPS connection.
// Only this worker ever touches stdin/stdout. An uncertain operation is never replayed here.
internal sealed class LobbyWire : IDisposable {
    readonly int profile;
    readonly string session=Guid.NewGuid().ToString("N");
    readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=400000};
    Process process;
    internal LobbyWire(int number){profile=number;}
    internal LobbyState Send(string action,string value,string reference) {
        try {
            if(process==null||process.HasExited) {
                Dispose();
                var root=UpdateInstall.SystemDir(UpdateInstall.InstallRoot);
                var cfg=new ProcessStartInfo(Path.Combine(root,"sf3-net.exe"),"lobby "+profile) {
                    CreateNoWindow=true,UseShellExecute=false,WorkingDirectory=root,
                    RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=new UTF8Encoding(false),
                    RedirectStandardError=true
                };
                process=Process.Start(cfg);
                process.BeginErrorReadLine();
            }
            byte[] line=Encoding.UTF8.GetBytes(json.Serialize(new {session,action,value,@ref=reference})+"\n");
            var channel=process.StandardInput.BaseStream;
            channel.Write(line,0,line.Length);channel.Flush();
            var response=process.StandardOutput.ReadLineAsync();
            if(!response.Wait(7700)||response.Result==null)throw new IOException();
            var state=json.Deserialize<LobbyState>(response.Result);
            if(state==null||(state.error==null&&(state.players==null||state.messages==null)))throw new IOException();
            return state;
        }catch(Exception){
            Dispose();return new LobbyState{error="network"};
        }
    }
    public void Dispose() {
        var p=process;process=null;
        if(p==null)return;
        try {
            if(!p.HasExited) {
                try{p.StandardInput.Close();}catch(IOException){}
                if(!p.WaitForExit(600))p.Kill();
            }
        }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        finally{p.Dispose();}
    }
}
}
