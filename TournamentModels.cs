using System;
namespace Next {
internal sealed class TourEvent {
    public long now {get;set;}
    public string id {get;set;}="";
    public string name {get;set;}="";
    public string description {get;set;}="";
    public string format {get;set;}="";
    public string seed {get;set;}="";
    public string minRank {get;set;}="";
    public string maxRank {get;set;}="";
    public string region {get;set;}="";
    public string state {get;set;}="";
    public string owner {get;set;}="";
    public string ownerName {get;set;}="";
    public string code {get;set;}="";
    public string role {get;set;}="";
    public long start {get;set;}
    public long revision {get;set;}
    public int drawVersion {get;set;}
    public string[] previewSeeds {get;set;}=Array.Empty<string>();
    public bool manualDraw {get;set;}
    public int artVersion {get;set;}
    public string artHash {get;set;}="";
    public int controlVersion {get;set;}
    public bool startHeld {get;set;}
    public bool frozen {get;set;}
    public bool locked {get;set;}
    public bool wifi {get;set;}
    public bool reset {get;set;}
    public bool joined {get;set;}
    public bool @checked {get;set;}
    public bool listed {get;set;}
    public bool serialFinals {get;set;}
    public bool sideLottery {get;set;}
    public int capacity {get;set;}
    public int emblem {get;set;}
    public int ft {get;set;}
    public int finalFt {get;set;}
    public int tables {get;set;}
    public int maxPing {get;set;}
    public int checkMinutes {get;set;}
    public int count {get;set;}
    public int waiting {get;set;}
    public TourPlayer[] players {get;set;}=Array.Empty<TourPlayer>();
    public TourMatch[] matches {get;set;}=Array.Empty<TourMatch>();
    public ChatLine[] messages {get;set;}=Array.Empty<ChatLine>();
    public bool dualChat {get;set;}
    public bool canPlayerChat {get;set;}
    public ChatLine[] publicMessages {get;set;}=Array.Empty<ChatLine>();
    public string chatChannel {get;set;}="";
    public bool chatOpen {get;set;}
    public int spectatorCount {get;set;}
    public TourSpectator[] spectators {get;set;}=Array.Empty<TourSpectator>();
}
internal sealed class TourSpectator {
    public string id {get;set;}="";
    public string name {get;set;}="";
    public string country {get;set;}="";
    public string status {get;set;}="";
    public int avatar {get;set;}=-1;
    public int match {get;set;}
}
internal sealed class TourPlayer {
    public string id {get;set;}="";
    public string name {get;set;}="";
    public string country {get;set;}="";
    public string status {get;set;}="";
    public string role {get;set;}="";
    public int avatar {get;set;}
    public int elo {get;set;}
    public int place {get;set;}
    public bool @checked {get;set;}
    public bool listed {get;set;}
    public bool online {get;set;}
}
internal sealed class TourMatch {
    public long liveSince {get;set;}
    public int[] gameWinners {get;set;}=Array.Empty<int>();
    public bool live {get;set;}
    public string stage {get;set;}="";
    public string left {get;set;}="";
    public string right {get;set;}="";
    public string winner {get;set;}="";
    public string state {get;set;}="";
    public string reason {get;set;}="";
    public int id {get;set;}
    public int round {get;set;}
    public int group {get;set;}
    public int index {get;set;}
    public int leftWins {get;set;}
    public int rightWins {get;set;}
    public int fromLeft {get;set;}
    public int fromRight {get;set;}
    public int target {get;set;}
    public int table {get;set;}
    public int watchers {get;set;}
    public long until {get;set;}
    public bool leftReady {get;set;}
    public bool rightReady {get;set;}
}
internal sealed class TourHistory {
    public string id {get;set;}="";
    public string name {get;set;}="";
    public int emblem {get;set;}
    public int place {get;set;}
    public int count {get;set;}
    public long start {get;set;}
    public bool featured {get;set;}
}
internal sealed class TourCall {
    public int maxPing {get;set;}
    public string stage {get;set;}="";
    public string format {get;set;}="";
    public string reason {get;set;}="";
    public int round {get;set;}
    public int group {get;set;}
    public int table {get;set;}
    public int myWins {get;set;}
    public int otherWins {get;set;}
    public int replayGame {get;set;}
    public bool finalStage {get;set;}
    public bool listed {get;set;}
    public bool startHeld {get;set;}
    public long now {get;set;}
    public string id {get;set;}="";
    public string name {get;set;}="";
    public string opponent {get;set;}="";
    public string opponentId {get;set;}="";
    public string state {get;set;}="";
    public int match {get;set;}
    public int target {get;set;}
    public bool ready {get;set;}
    public long until {get;set;}
}
}
