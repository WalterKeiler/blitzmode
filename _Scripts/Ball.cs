using Godot;
using System;
using System.Collections.Generic;

public partial class Ball : RigidBody3D
{
    public const float BALLHEIGHTMULTIPLIER = .5f;

    public static Ball Instance { get; private set; }

    private RigidBody3D rb;
    
    [Export] public BallState ballState;
    [Export] public float ballSpeed;
    [Export] public float catchDelay;
    [Export] public float fumbleDelay = 1;
    [Export] public Vector3 startPoint;
    [Export] public Vector3 endPoint;

    public PlayerController throwingPlayer;
    
    private BallCatchData bestOption;
    
    public List<BallCatchData> catchOptions;
    public static event Action<bool> BallCaught;

    float inAirTimer;
    
    private bool crossedLOS = false;
    private bool init = false;
    private bool isSnap = false;

    private PlayManager pm;
    private GameManager gm;
    
    public override void _Ready()
    {
        Freeze = true;
        pm = PlayManager.Instance;
        gm = GameManager.Instance;
    }
    
    public override void _EnterTree()
    {
        Instance = this;
        base._EnterTree();
        PlayManager.InitPlay += Init;
        PlayerController.Snapped += Snap;
        PlayerController.CrossedLOS += PlayerControllerOnCrossedLOS;
        PlayManager.EndPlay += EndPlay;
    }

    public override void _ExitTree()
    {
        base._ExitTree();
        PlayManager.InitPlay -= Init;
        PlayerController.Snapped -= Snap;
        PlayerController.CrossedLOS -= PlayerControllerOnCrossedLOS;
        PlayManager.EndPlay -= EndPlay;
    }

    private void PlayerControllerOnCrossedLOS(bool obj)
    {
        crossedLOS = true;
    }

    void Init(bool isST)
    {
        init = true;
        Freeze = true;
        crossedLOS = false;
        if(!isST)
        {
            ballState = BallState.Held;
            endPoint = Vector3.Inf;
            startPoint = Vector3.Inf;
        }
    }

    void EndPlay(bool b)
    {
        init = false;
    }

    void Snap(bool isSpecialTeams)
    {
        if(ballState == BallState.Free) return;
        if(isSpecialTeams)
        {
            init = true;
            return;
        }
        
        
        GD.Print("Snap");
        
        PlayerController qb = GameManager.Instance.offencePlayers.Find(x => x.playerStats.PlayerType == PlayerType.Quarterback);
        startPoint = GlobalPosition;
        Vector3 dir = GlobalPosition.DirectionTo(qb.GlobalPosition);
        dir.Y = 0;
        dir = dir.Normalized();
        endPoint = qb.GlobalPosition + (dir * 6);// + Vector3.Up * .75f;
        BallCatchData data = new BallCatchData
        {
            BallDot = 1,
            CatchPriority = 10000,
            DistanceToBall = qb.GlobalPosition.DistanceTo(Ball.Instance.GlobalPosition),
            DistanceToTarget = qb.GlobalPosition.DistanceTo(Ball.Instance.GlobalPosition),
            Player = qb
        };
        AddCatchOption(data);
        ballState = BallState.Snapped;
        isSnap = true;
    }
    
    public override void _PhysicsProcess(double delta)
    {
        if (isSnap)
        {
            Move(delta);
            inAirTimer += (float)delta;
            
            if (bestOption != null && GlobalPosition.DistanceTo(bestOption.Player.GlobalPosition) <= 1f)
            {
                GD.Print("Snap Caught");
                Caught(bestOption.Player);
            }
        }
        
        if(!init) return;
        if (ballState == BallState.Thrown)
        {
            inAirTimer += (float)delta;
            Move(delta);
            if (bestOption != null && ((GlobalPosition.DistanceTo(bestOption.Player.GlobalPosition) <= 5f &&
                                        GlobalPosition.DistanceTo(endPoint) <= (startPoint.DistanceTo(endPoint) / 2)) || bestOption.CalculateScore() >= 600))
            {
                if (bestOption.Player.isOffence && inAirTimer >= catchDelay)
                {
                    bestOption.Player.aiManager.overrideTargetPoint = endPoint;
                }
            }
            if (bestOption != null && GlobalPosition.DistanceTo(bestOption.Player.GlobalPosition) <= 1f)
            {
                GD.Print("Caught");
                Caught(bestOption.Player);
            }
        }

        if (ballState == BallState.Free || ballState == BallState.Fumbled)
        {
            Freeze = false;
            inAirTimer += (float)delta;
        }
        
        if (ballState == BallState.Held && !pm.midTurnover && !pm.inbetweenPlays && 
            (GlobalPosition.X * pm.PlayDirection >= GameManager.Instance.fieldLength / 2f &&
             GlobalPosition.X * pm.PlayDirection <=
             (GameManager.Instance.fieldLength / 2f) + GameManager.Instance.EndzoneDepth))
        {
            pm.InvokeEndPlay(true);
        }

        if (ballState == BallState.Free && pm.isKickoff && !pm.inbetweenPlays && 
            (GlobalPosition.X * -pm.PlayDirection >= GameManager.Instance.fieldLength / 2f &&
             GlobalPosition.X * -pm.PlayDirection <=
             (GameManager.Instance.fieldLength / 2f) + GameManager.Instance.EndzoneDepth))
        {
            float ballPos = pm.PlayDirection == 1 ? -(GameManager.Instance.fieldLength / 2f - GameManager.Instance.touchBackDistance) : GameManager.Instance.fieldLength - GameManager.Instance.touchBackDistance;
            
            GlobalPosition = Vector3.Right * ballPos;
            
            pm.Turnover(false, pm.PlayDirection);
            pm.InvokeEndPlay(true);
        }
        
        if ((Mathf.Abs(GlobalPosition.Z) >= (GameManager.Instance.fieldWidth + 1.5f) / 2f ||
            Mathf.Abs(GlobalPosition.X) >= (GameManager.Instance.fieldLength / 2f) + GameManager.Instance.EndzoneDepth / 2f)  && !pm.inbetweenPlays)
        {
            pm.InvokeEndPlay(ballState == BallState.Held);
        }
    }

    public void Caught(PlayerController catchPlayer)
    {
        float d = ballState != BallState.Fumbled ? catchDelay : fumbleDelay;
        if(inAirTimer <= d) return;
        GD.Print("landPos: " + GlobalPosition + " TargetPos: " + endPoint + " Error: " + GlobalPosition.DistanceTo(endPoint));

        GD.Print(inAirTimer);
        inAirTimer = 0;
        init = true;
        catchPlayer.HasBall = true;
        Reparent(catchPlayer);
        
        Freeze = true;
        Position = Vector3.Up;
        ballState = BallState.Held;

        if (ballState is BallState.Free or BallState.Fumbled)
        {
            BallCaught?.Invoke(catchPlayer.isOffence);
            
            catchPlayer.SetPlayerControlled(catchPlayer.isOffence);
            return;
        }
        
        if (isSnap)
        {
            isSnap = false;
            GameManager.Instance.GetPlayerControlledPlayer(true).SetAIControlled();
            catchPlayer.SetPlayerControlled(catchPlayer.isOffence);
            catchPlayer.ballControll = PlayerController.BALLCONTROLLOFFSNAP;
            return;
        }
        
        if (throwingPlayer != null && throwingPlayer.PlayerAction.Contains(PlayerActions.Throw))
            throwingPlayer.PlayerAction.Remove(PlayerActions.Throw);
        
        catchPlayer.ballControll = PlayerController.BALLCONTROLLOFFTHROW;
        
        if(throwingPlayer != null && catchPlayer.isOffence == throwingPlayer.isOffence)
        {
            throwingPlayer ??= GameManager.Instance.GetPlayerControlledPlayer(true);
            
            if(throwingPlayer != catchPlayer)
                throwingPlayer.ChangePlayer(catchPlayer);
            
            if(ballState == BallState.Thrown || crossedLOS)
                BallCaught?.Invoke(true);
        }
        else
        {
            BallCaught?.Invoke(false);
        }
        if (pm.isKickoff)
        {
            catchPlayer.SetPlayerControlled(true);
        }
    }
    
    void Move(double delta)
    {
        Vector3 moveDirection = CalculateBallDirection(delta);
        //GD.Print(delta);
        float s = isSnap ? ballSpeed / 2 : ballSpeed;
        if(GlobalPosition.Y >= .15f)
        {
            GlobalPosition += moveDirection * s;

            LookAt(GlobalPosition + moveDirection);
            ((Node3D)GetChild(0)).RotateZ(this.ballSpeed);
        }
        else
        {
            GD.Print("landPos: " + GlobalPosition + " TargetPos: " + endPoint + " Error: " + GlobalPosition.DistanceTo(endPoint));
            if(ballState == BallState.Thrown && !pm.isKickoff && !pm.inbetweenPlays)
            {
                GD.Print("Incomplete Pass");
                pm.InvokeEndPlay(false);
                return;
            }
            init = true;
            isSnap = false;
            ballState = BallState.Free;
            Freeze = false;
            ApplyImpulse(moveDirection * s * 100);
        }
    }

    public void Fumble()
    {
        Reparent(GetTree().Root.GetChild(0));
        ballState = BallState.Fumbled;
        Freeze = false;
        Vector3 moveDirection = new Vector3(gm.rand.Next(10) / 10f, .5f, gm.rand.Next(10) / 10f).Normalized();
        ApplyImpulse(moveDirection * 5);
    }
    
    public void ResetCatchData()
    {
        catchOptions = new List<BallCatchData>();
        bestOption = null;
    }
    
    public void AddCatchOption(BallCatchData data)
    {
        catchOptions ??= new List<BallCatchData>();
        catchOptions.Add(data);
        EvaluateCatchOptions();
    }

    public void EvaluateCatchOptions()
    {
        BallCatchData bestPick = catchOptions[0];
        float bestScore = bestPick.CalculateScore();
        foreach (var data in catchOptions)
        {
            float score = data.CalculateScore();
            if (bestScore <= score)
            {
                bestPick = data;
                bestScore = score;
            }
        }
        bestOption = bestPick;
    }

    public Vector3 CalculateBallDirection(double delta)
    {
        if (bestOption is {CatchPriority: > 10000000}) endPoint = bestOption.Player.GlobalPosition;

        Vector3 midPoint = endPoint.Lerp(startPoint, .5f);
        float distance = startPoint.DistanceTo(endPoint);
        midPoint.Y = Mathf.Clamp(BALLHEIGHTMULTIPLIER * distance, 1, 10);
        if (pm.isKickoff) midPoint.Y *= 2;
        if (isSnap) midPoint.Y = 2;
        Vector3 upDir = startPoint.DirectionTo(midPoint);
        Vector3 downDir = GlobalPosition.DirectionTo(endPoint);

        Vector2 s = new Vector2(startPoint.X, startPoint.Z);
        Vector2 c = new Vector2(GlobalPosition.X, GlobalPosition.Z);
        Vector2 m = new Vector2(midPoint.X, midPoint.Z);
        Vector2 e = new Vector2(endPoint.X, endPoint.Z);

        float t = s.DistanceTo(c) / distance;

        float t2 = m.DistanceTo(c) / (distance / 2);

        t = Mathf.Clamp(t + .01f, 0, 1);

        Vector2 xz = s.Lerp(e, t);

        float y = Mathf.Lerp(midPoint.Y, 0, t2);

        Vector3 p = new Vector3(xz.X, y, xz.Y);

        if (t >= .999f || !pm.isKickoff) downDir = midPoint.DirectionTo(endPoint);

        Vector3 dir = upDir.Lerp(downDir, t);
        //ir = GlobalPosition.DirectionTo(p);
        return dir.Normalized();
    }
}

public class BallCatchData
{
    public const float CHECKDISTANCE = 5f;

    public PlayerController Player;
    public float CatchPriority;
    public float DistanceToTarget;
    public float DistanceToBall;
    public float BallDot;

    public float CalculateScore()
    {
        if (!Player.CanCatch) return 0;
        
        float mod = 1;
        if (Player.isOffence) mod = 1.05f;
        float dt = 1;
        if (DistanceToTarget <= CHECKDISTANCE) dt = Mathf.Lerp(1, 10, (CHECKDISTANCE - DistanceToTarget) / CHECKDISTANCE);
        
        float db = 1;
        if (DistanceToBall <= CHECKDISTANCE) db = Mathf.Lerp(1, 10,  (CHECKDISTANCE - DistanceToBall) / CHECKDISTANCE);
        
        float score = CatchPriority * dt * db * mod;

        return score;
    }
}

public enum BallState
{
    Held,
    Thrown,
    Free,
    Snapped,
    Fumbled
}