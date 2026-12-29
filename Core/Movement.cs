using System;
using System.Collections.Generic;
using System.Linq;
using static System.Math;

namespace StrafeAnalyzer;

// Source command buttons. Never sent back to the engine.
[Flags]
public enum Buttons { Jump=2, Duck=4, Forward=8, Back=16, Left=512, Right=1024 }
public enum Direction { Left=-1, None=0, Right=1, Forward, Back, ForwardLeft, ForwardRight, BackLeft, BackRight, Counter }
public enum Sync { Counter, Synced, Missed }
public enum Timing { Early, Perfect, Late }

public static class SyncTiming {
    public const int Target=-1;
    public static int Error(int raw)=>raw-Target;
    public static Timing Grade(int raw)=>raw==Target ? Timing.Perfect : raw<Target ? Timing.Early : Timing.Late;
}

public sealed class Tick {
    public int Number, Command, FpsMax=-1;
    public Buttons Keys;
    public float Time, Interval, X, Y, Z, Vx, Vy, Vz, Pitch, Yaw, Roll, AirAccel, Gravity, ForwardMove, SideMove;
    public bool Ground, Crouched;
    public bool Jump => (Keys & Buttons.Jump)!=0;
    public bool Duck => (Keys & Buttons.Duck)!=0;
    public bool Valid => Number>=0 && Command>0 && Time>=0 && Time<1e8 && Interval>=0.001 && Interval<=0.1
        && AirAccel>=0 && AirAccel<=100000 && Gravity>=0 && Gravity<=100000 && FpsMax>=-1
        && Abs(X)<1e7 && Abs(Y)<1e7 && Abs(Z)<1e7 && Abs(Vx)<1e6 && Abs(Vy)<1e6 && Abs(Vz)<1e6
        && Abs(Yaw)<=3600 && Abs(Pitch)<=360 && Abs(Roll)<=360 && Abs(ForwardMove)<1e6 && Abs(SideMove)<1e6;
}

public sealed class Sample {
    public Tick Tick;
    public double Speed, Delta, DisplayYaw, Ideal;
    public Direction Mouse, Key, Strafe;
    public Sync State;
    public int Jumps, Strafes;
    public int? Latency, RiseTicks;
    public (Direction side,double angle,double ideal)? CompletedTurn;
    public Timing? Grade=>Latency.HasValue ? SyncTiming.Grade(Latency.Value) : (Timing?)null;
    public bool Lost, Takeoff, Break;
}

// Bounded storage. Index zero is always the oldest sample.
public sealed class Ring<T> {
    readonly T[] items;
    int start;
    public int Count { get; private set; }
    public Ring(int capacity) { items=new T[Max(1,Min(4096,capacity))]; }
    public T this[int index] => index>=0 && index<Count ? items[(start+index)%items.Length] : throw new ArgumentOutOfRangeException();
    public void Add(T value) {
        items[(start+Count)%items.Length]=value;
        if(Count<items.Length) Count++;
        else start=(start+1)%items.Length;
    }
    public void Clear() { Array.Clear(items,0,items.Length); start=Count=0; }
    public T[] Last(int n) {
        int length=Max(0,Min(n,Count));
        var result=new T[length];
        for(int i=0;i<length;i++) result[i]=this[Count-length+i];
        return result;
    }
}

public sealed class Analyzer {
    public Ring<Sample> History { get; }
    public Ring<Sample> Switches { get; }
    public Sample Latest => History.Count==0 ? null : History[History.Count-1];
    readonly double tolerance;
    readonly bool smooth;
    int? rising;
    Direction risingSide;
    int groundTicks;
    public Analyzer(int history=512,int switches=32,double tolerance=0.01,bool smooth=true) {
        History=new Ring<Sample>(Max(2,history));
        Switches=new Ring<Sample>(switches);
        this.tolerance=tolerance>=0 && tolerance<=1000 ? tolerance : 0.01;
        this.smooth=smooth;
    }
    public void Reset() {
        History.Clear(); Switches.Clear(); groundTicks=0; rising=null; risingSide=Direction.None;
    }
    public static double Wrap(double angle) {
        if(double.IsNaN(angle)||double.IsInfinity(angle)) throw new ArgumentOutOfRangeException(nameof(angle));
        angle%=360;
        return angle>180 ? angle-360 : angle< -180 ? angle+360 : angle;
    }
    public static Direction KeyDirection(Buttons keys) {
        bool a=(keys&Buttons.Left)!=0, d=(keys&Buttons.Right)!=0, w=(keys&Buttons.Forward)!=0, s=(keys&Buttons.Back)!=0;
        if(a&&d || w&&s) return Direction.Counter;
        if(w) return a ? Direction.ForwardLeft : d ? Direction.ForwardRight : Direction.Forward;
        if(s) return a ? Direction.BackLeft : d ? Direction.BackRight : Direction.Back;
        return a ? Direction.Left : d ? Direction.Right : Direction.None;
    }
    public static Direction Side(Direction key) => key switch {
        Direction.Left or Direction.ForwardLeft or Direction.BackLeft => Direction.Left,
        Direction.Right or Direction.ForwardRight or Direction.BackRight => Direction.Right,
        _ => Direction.None
    };
    public static double Perfect(double speed, double interval, double airAccel) =>
        Atan2(Min(30,interval*30*airAccel),speed)*180/PI;

    // Keep the measured mouse run minus key run. Grade against the target separately.
    int Latency(Direction side) {
        int mouse=0, key=0;
        for(int i=History.Count-1;i>=0;i--) {
            var h=History[i];
            if(h.Mouse!=side && h.Mouse!=Direction.None) break;
            mouse++;
        }
        for(int i=History.Count-1;i>=0;i--) {
            var h=History[i];
            if(Side(h.Key)!=side && h.Key!=Direction.None) break;
            key++;
        }
        return mouse-key;
    }
    public Sample Add(Tick t) {
        if(t==null || !t.Valid) return null;
        var prev=Latest;
        if(prev!=null && t.Command<=prev.Tick.Command) return null;
        // SRCDS can process several user commands on one server tick. GetGameTime()
        // can then go backwards even when every command arrived in order.
        if(prev!=null && (t.Command!=prev.Tick.Command+1 || t.Number<prev.Tick.Number || Abs(t.Interval-prev.Tick.Interval)>0.00001)) {
            Reset(); prev=null;
        }
        var s=new Sample {Tick=t,Break=prev==null,Key=KeyDirection(t.Keys),
            Speed=Sqrt((double)t.Vx*t.Vx+(double)t.Vy*t.Vy), Delta=prev==null ? 0 : Wrap(t.Yaw-prev.Tick.Yaw)};
        s.Mouse=s.Delta>0 ? Direction.Left : s.Delta<0 ? Direction.Right : Direction.None;
        var side=Side(s.Key);
        s.State=s.Key==Direction.Counter ? Sync.Counter : s.Mouse!=Direction.None && side==s.Mouse ? Sync.Synced : Sync.Missed;
        bool settled=groundTicks>=2;
        s.Ideal=settled ? 1.18 : Perfect(s.Speed,t.Interval,t.AirAccel);
        s.DisplayYaw=Abs(s.Delta);
        if(smooth && History.Count>=4 && s.DisplayYaw>0) {
            double sum=0;
            for(int i=1;i<=4;i++) sum+=Abs(History[History.Count-i].Delta);
            if(sum/4>1.3*s.DisplayYaw) s.DisplayYaw*=1.75;
        }
        if(prev!=null) {
            s.Lost=s.Speed-prev.Speed < -tolerance;
            s.Takeoff=prev.Tick.Ground && !t.Ground && t.Vz>0 && (t.Jump || prev.Tick.Jump || t.Vz>100);
            if(!settled) { s.Jumps=prev.Jumps; s.Strafes=prev.Strafes; s.Strafe=prev.Strafe; }
            else rising=null;
            if(s.Takeoff) s.Jumps++;
        }
        if(s.Mouse!=Direction.None && s.Mouse!=risingSide) rising=null;
        if(s.Mouse!=Direction.None && prev!=null && prev.Strafe!=Direction.None && s.Mouse!=prev.Strafe && !settled && risingSide!=s.Mouse) {
            rising=t.Command; risingSide=s.Mouse;
        }
        if(s.State==Sync.Synced) {
            if(s.Strafe!=Direction.None && s.Strafe!=side) {
                s.Strafes++; s.Latency=Latency(side);
                Switches.Add(s);
            }
            s.Strafe=side;
        }
        if(rising.HasValue && s.Mouse==risingSide && s.Ideal>0 && Abs(s.Delta)>=0.8*s.Ideal) {
            s.RiseTicks=t.Command-rising.Value;
            rising=null;
        }
        if(s.Mouse!=Direction.None) risingSide=s.Mouse;
        groundTicks=t.Ground ? Min(2,groundTicks+1) : 0;
        History.Add(s);
        // Keep the last reading available after landing, including during replay seeks.
        s.CompletedTurn=prev?.CompletedTurn;
        if(s.Latency.HasValue && s.Strafes>=2)
            s.CompletedTurn=Coaching.LastTurn(History.Last(History.Count)) ?? s.CompletedTurn;
        return s;
    }
}

// README-only instruments in upstream. Estimates are passive and use no map or engine memory.
public static class Coaching {
    // Measure the last complete interval between synced switches in the same jump chain.
    public static (Direction side,double angle,double ideal)? LastTurn(Sample[] window) {
        int end=Array.FindLastIndex(window,s=>s.Latency.HasValue);
        if(end<=0 || window[end].Strafes<2) return null;
        var side=window[end].Strafe==Direction.Left ? Direction.Right : Direction.Left;
        double angle=0, ideal=0;
        for(int i=end-1;i>=0;i--) {
            var s=window[i];
            if(s.Break || s.Strafe!=side || s.Strafes!=window[end].Strafes-1) return null;
            angle+=side==Direction.Left ? s.Delta : -s.Delta;
            ideal+=s.Ideal;
            if(s.Latency.HasValue) return (side,angle,ideal);
        }
        return null;
    }
    public static double? Sensitivity(Sample[] window) {
        var air=window.Where(s=>!s.Tick.Ground && !s.Break && !s.Lost && s.State==Sync.Synced && s.Speed>30 && s.Ideal>0).ToArray();
        if(air.Length<8) return null;
        double actual=air.Sum(s=>Abs(s.Delta));
        return actual>0.001 ? air.Sum(s=>s.Ideal)/actual : null;
    }
    public static double? Range(Sample[] window,int count) {
        if(count<1) return null;
        double sum=0;
        bool landed=false;
        for(int i=window.Length-1;i>=0;i--) {
            if(!landed) { landed=window[i].Tick.Ground; continue; }
            if(window[i].Tick.Ground) { if(sum>0) break; continue; }
            sum+=window[i].Ideal;
            if(window[i].Takeoff) return sum/count;
        }
        return null;
    }
    // Frictionless, flat landing plane at takeoff height. Ideal one-tick turns, no collision prediction.
    public static double? FlightDistance(Sample s,double launchZ) {
        var t=s.Tick;
        if(t.Ground || t.Crouched || t.Gravity<=0 || t.Z<launchZ) return null;
        double speed=s.Speed, height=t.Z-launchZ, vz=t.Vz, dt=t.Interval, distance=0;
        double accel=Min(30,dt*30*t.AirAccel);
        for(int i=0;i<1024;i++) {
            height+=(vz-t.Gravity*dt/2)*dt;
            vz-=t.Gravity*dt;
            speed=Sqrt(speed*speed+accel*accel);
            distance+=speed*dt;
            if(height<=0) return distance;
        }
        return null;
    }
    public static double VelocityYaw(Tick t) => Atan2(t.Vy,t.Vx)*180/PI;
    public static double? Tempo(Sample[] switches) {
        if(switches.Length<2) return null;
        double elapsed=(switches[switches.Length-1].Tick.Command-switches[0].Tick.Command)*switches[0].Tick.Interval;
        return elapsed>0 ? (switches.Length-1)/elapsed : null;
    }
    public static double WishYaw(Tick t) => t.Yaw+Atan2(-t.SideMove,t.ForwardMove)*180/PI;
    public static double DeadHalfAngle(double speed) => speed>30 ? Acos(30/speed)*180/PI : 0;
}
