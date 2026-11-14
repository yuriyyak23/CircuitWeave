using System.Buffers.Binary;
using System.Text;
using System.Reflection;
using System.Runtime.CompilerServices;
using HybridCPU_ISE.Arch;
using YAKSys_Hybrid_CPU.Core.Decoder;
using YAKSys_Hybrid_CPU.Core;
using YAKSys_Hybrid_CPU.Core.Execution.DmaStreamCompute;
using YAKSys_Hybrid_CPU.Core.Execution.ExternalAccelerators.Descriptors;

bool emptyMode = args.Length == 2 && args[0] == "--empty-guards";
bool prefixMode = args.Length == 2 && args[0] == "--prefix-vectors";
bool opcodeMode = args.Length == 2 && args[0] == "--opcode-vectors";
bool slotClassMode = args.Length == 2 && args[0] == "--slot-class-vectors";
bool laneMode = args.Length == 2 && args[0] == "--lane-chooser-vectors";
bool stageBMode = args.Length == 2 && args[0] == "--stage-b-vectors";
bool stageAMode = args.Length == 2 && args[0] == "--stage-a-vectors";
bool capacityMode = args.Length == 2 && args[0] == "--class-capacity-vectors";
bool stageACapacityMode = args.Length == 2 && args[0] == "--stage-a-capacity-vectors";
bool admissionMode = args.Length == 2 && args[0] == "--admission-vectors";
bool twoAdmissionMode = args.Length == 2 && args[0] == "--two-admission-vectors";
bool fourAdmissionMode = args.Length == 2 && args[0] == "--four-admission-vectors";
if ((!emptyMode && !prefixMode && !opcodeMode && !slotClassMode && !laneMode && !stageBMode && !stageAMode && !capacityMode && !stageACapacityMode && !admissionMode && !twoAdmissionMode && !fourAdmissionMode && args.Length != 1) || !Path.IsPathFullyQualified(args[^1])) throw new ArgumentException("Expected optional mode and new absolute output file.");
var outputPath = Path.GetFullPath(args[^1]);
var temp = Path.GetFullPath(Path.GetTempPath());
if (!outputPath.StartsWith(temp, StringComparison.OrdinalIgnoreCase) || File.Exists(outputPath))
    throw new InvalidDataException("Output must be new and inside TEMP.");
for (var d = new DirectoryInfo(Path.GetDirectoryName(outputPath)!); d is not null; d = d.Parent)
    if ((d.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Linked output ancestor unsupported.");
if (twoAdmissionMode || fourAdmissionMode)
{
    var legality=DispatchProxy.Create<IRuntimeLegalityService,StageALegalityProxy>(); var proxy=(StageALegalityProxy)(object)legality;
    var scheduler=new MicroOpScheduler(legality); var type=typeof(MicroOpScheduler); const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
    var admission=type.GetMethod("TryClassAdmission",flags)!; var materialize=type.GetMethod("TryMaterializeLane",flags)!;
    var templateType=type.GetNestedType("ClassTemplateAdmissionState",BindingFlags.NonPublic)!; var create=templateType.GetMethod("Create",BindingFlags.Public|BindingFlags.Static)!;
    var budgetField=templateType.GetField("_templateBudget",flags)!; var capacityField=type.GetField("_classCapacity",flags)!;
    var history=(int[])type.GetField("_previousPhaseLane",flags)!.GetValue(scheduler)!; var replayField=type.GetField("_currentReplayPhase",flags)!;
    var role=type.GetNestedType("LaneMaterializationRole",BindingFlags.NonPublic)!; var micro=new StageBTestMicroOp(); var assist=(MicroOp)RuntimeHelpers.GetUninitializedObject(typeof(AssistMicroOp));
    var randomTwo=new Random(1107219); using var twoOutput=new StreamWriter(new FileStream(outputPath,FileMode.CreateNew,FileAccess.Write,FileShare.None),new UTF8Encoding(false));
    for(int test=0;test<12000;test++)
    {
        var input=new SortedDictionary<string,ulong>(StringComparer.Ordinal); var expected=new SortedDictionary<string,ulong>(StringComparer.Ordinal);
        byte[] totals=Enumerable.Range(0,6).Select(_=>(byte)randomTwo.Next(1,5)).ToArray(), used=Enumerable.Range(0,6).Select(_=>(byte)randomTwo.Next(0,4)).ToArray();
        byte[] budgetTotals=Enumerable.Range(0,6).Select(_=>(byte)randomTwo.Next(0,4)).ToArray(); bool hit=randomTwo.Next(2)!=0;
        if(test%10<2){Array.Fill(totals,(byte)4);Array.Fill(used,(byte)0);Array.Fill(budgetTotals,(byte)3);hit=true;}
        SlotClassCapacityState MakeCapacity(byte[] t,byte[] u)=>new(){AluTotal=t[0],AluOccupied=u[0],LsuTotal=t[1],LsuOccupied=u[1],DmaStreamTotal=t[2],DmaStreamOccupied=u[2],BranchControlTotal=t[3],BranchControlOccupied=u[3],SystemSingletonTotal=t[4],SystemSingletonOccupied=u[4],MatrixTileStreamTotal=t[5],MatrixTileStreamOccupied=u[5]};
        var cap=MakeCapacity(totals,used); capacityField.SetValue(scheduler,cap);
        var initialBudget=new TemplateBudget(new ClassCapacityTemplate(MakeCapacity(budgetTotals,new byte[6]))); object template=hit?create.Invoke(null,[initialBudget])!:Activator.CreateInstance(templateType)!;
        var templateBudget=(TemplateBudget)budgetField.GetValue(template)!;
        for(int j=0;j<8;j++){history[j]=randomTwo.Next(-1,9);input["previous"+j]=unchecked((uint)history[j]);input["budget"+j]=(ulong)templateBudget.GetRemaining((SlotClass)j);}
        for(int j=0;j<6;j++){input["total"+j]=totals[j];input["occupied"+j]=used[j];}
        bool replay=randomTwo.Next(2)!=0,stable=replay&&randomTwo.Next(2)!=0; byte donor=stable?(byte)randomTwo.Next(1,256):(byte)0;
        if(test%10<2){replay=false;stable=false;donor=0;}
        replayField.SetValue(scheduler,new ReplayPhaseContext(replay,1,0,1,stable?1UL:0UL,8,donor,ReplayPhaseInvalidationReason.None));
        byte occupancy=test%10<2?(byte)0:(byte)randomTwo.Next(256); int injections=test%10<2?0:randomTwo.Next(2); input["occupancy"]=occupancy; input["current_injections"]=(uint)injections;
        input["template_hit"]=hit?1UL:0; input["replay_active"]=replay?1UL:0; input["stable_donor"]=stable?1UL:0; input["donor_mask"]=donor;
        int firstClass=test%10==0?0:test%10==1?2:randomTwo.Next(6);
        for(int c=0;c<(fourAdmissionMode?4:2);c++)
        {
            byte cls=(byte)(c==0||test%2==0?firstClass:randomTwo.Next(6)); bool allowed=randomTwo.Next(2)!=0,isAssist=randomTwo.Next(2)!=0,suppress=randomTwo.Next(2)!=0,opportunistic=randomTwo.Next(2)!=0;
            byte pin=(byte)randomTwo.Next(3),pinned=(byte)randomTwo.Next(12),permitted=(byte)randomTwo.Next(256); string prefix="c"+c+"_";
            if(test%10<2){cls=(byte)firstClass;allowed=true;isAssist=false;suppress=false;opportunistic=false;pin=test%10==0?(byte)0:(byte)1;pinned=6;permitted=255;}
            bool present=!fourAdmissionMode||test%10<2||test%17!=0&&randomTwo.Next(2)!=0;
            if(fourAdmissionMode){input[prefix+"present"]=present?1UL:0;if(!present){cls=255;pin=255;pinned=255;}}
            input[prefix+"slot_class"]=cls; input[prefix+"legality_allowed"]=allowed?1UL:0; input[prefix+"is_assist"]=isAssist?1UL:0; input[prefix+"outer_allowed"]=suppress?0UL:1; input[prefix+"outer_reason"]=suppress?(ulong)TypedSlotRejectReason.ScoreboardReject:0UL;
            input[prefix+"pinning_kind"]=pin; input[prefix+"pinned_lane"]=pinned; input[prefix+"permitted_lanes"]=permitted; input[prefix+"opportunistic"]=opportunistic?1UL:0;
            if(!present){expected[prefix+"defined"]=1;expected[prefix+"accepted"]=0;expected[prefix+"selected_lane"]=0;expected[prefix+"reject_reason"]=0;expected[prefix+"stage_b_evaluated"]=0;continue;}
            var candidate=isAssist?assist:micro; candidate.Placement=new SlotPlacementMetadata{RequiredSlotClass=(SlotClass)cls,PinningKind=(SlotPinningKind)pin,PinnedLaneId=pinned}; candidate.IsMemoryOp=suppress;candidate.VirtualThreadId=0;scheduler.SuppressLsu=suppress;proxy.Allowed=allowed;
            object?[] a=[candidate,default(BundleResourceCertificate4Way),default(SmtBundleMetadata4Way),default(BoundaryGuardState),template,0,injections,TypedSlotRejectReason.None,true,null];
            bool accepted=(bool)admission.Invoke(scheduler,a)!; template=a[4]!; byte reason=(byte)(TypedSlotRejectReason)a[7]!; bool evaluated=accepted; int lane=0;
            if(evaluated){object?[] b=[candidate,occupancy,0,TypedSlotRejectReason.None,Enum.ToObject(role,opportunistic?0:1),permitted];accepted=(bool)materialize.Invoke(scheduler,b)!;if(accepted)lane=(int)b[2]!;reason=(byte)(TypedSlotRejectReason)b[3]!;}
            expected[prefix+"defined"]=1;expected[prefix+"accepted"]=accepted?1UL:0;expected[prefix+"selected_lane"]=(ulong)lane;expected[prefix+"reject_reason"]=reason;expected[prefix+"stage_b_evaluated"]=evaluated?1UL:0;
            if(accepted){occupancy|=(byte)(1<<lane);injections++;cap.IncrementOccupancy((SlotClass)cls);capacityField.SetValue(scheduler,cap);if(pin==0)history[cls]=lane;}
        }
        expected[fourAdmissionMode?"valid_all":"valid_pair"]=1; expected["final_next_occupancy"]=occupancy; expected["final_injections"]=(uint)injections;
        byte[] finalUsed=[cap.AluOccupied,cap.LsuOccupied,cap.DmaStreamOccupied,cap.BranchControlOccupied,cap.SystemSingletonOccupied,cap.MatrixTileStreamOccupied];
        for(int j=0;j<6;j++)expected["final_next_occupied"+j]=finalUsed[j]; templateBudget=(TemplateBudget)budgetField.GetValue(template)!;
        for(int j=0;j<8;j++){expected["final_budget"+j]=(ulong)templateBudget.GetRemaining((SlotClass)j);expected["final_previous"+j]=unchecked((uint)history[j]);}
        twoOutput.WriteLine(System.Text.Json.JsonSerializer.Serialize(new{input,expected}));
    }
    Console.WriteLine($"Compiled isolated model emitted 12000 {(fourAdmissionMode?"four":"two")}-candidate cases."); return;
}
if(capacityMode)
{
    var randomCapacity=new Random(333917);using var capacityOutput=new StreamWriter(new FileStream(outputPath,FileMode.CreateNew,FileAccess.Write,FileShare.None),new UTF8Encoding(false));
    for(int i=0;i<20000;i++)
    {
        byte cls=(byte)(i%8);byte[] totals=new byte[6],used=new byte[6];for(int n=0;n<6;n++){totals[n]=(byte)randomCapacity.Next(256);used[n]=(byte)randomCapacity.Next(256);}
        if(i<8192){int pair=(i/2048)%4;cls=(byte)(pair+2);totals[cls]=(byte)((i/256)%4);used[cls]=(byte)((i/64)%4);int alias=cls switch{2=>5,3=>4,4=>3,_=>2};used[alias]=(byte)((i/16)%4);}
        var state=new SlotClassCapacityState{AluTotal=totals[0],AluOccupied=used[0],LsuTotal=totals[1],LsuOccupied=used[1],DmaStreamTotal=totals[2],DmaStreamOccupied=used[2],BranchControlTotal=totals[3],BranchControlOccupied=used[3],SystemSingletonTotal=totals[4],SystemSingletonOccupied=used[4],MatrixTileStreamTotal=totals[5],MatrixTileStreamOccupied=used[5]};
        bool result=state.HasFreeCapacity((SlotClass)cls);capacityOutput.WriteLine(cls.ToString("x2")+" "+string.Join(" ",Enumerable.Range(0,6).SelectMany(n=>new[]{totals[n].ToString("x2"),used[n].ToString("x2")}))+" "+(result?"1":"0"));
    }
    Console.WriteLine("Compiled isolated model emitted 20000 class-capacity cases.");return;
}
if(stageAMode || stageACapacityMode || admissionMode)
{
    var legality=DispatchProxy.Create<IRuntimeLegalityService,StageALegalityProxy>();var proxy=(StageALegalityProxy)(object)legality;
    var scheduler=new MicroOpScheduler(legality);var schedulerType=typeof(MicroOpScheduler);
    var method=schedulerType.GetMethod("TryClassAdmission",BindingFlags.Instance|BindingFlags.NonPublic)??throw new InvalidDataException("Stage A method missing.");
    var templateType=schedulerType.GetNestedType("ClassTemplateAdmissionState",BindingFlags.NonPublic)??throw new InvalidDataException("Template state missing.");
    var budgetField=templateType.GetField("_templateBudget",BindingFlags.Instance|BindingFlags.NonPublic)??throw new InvalidDataException("Template budget missing.");
    var create=templateType.GetMethod("Create",BindingFlags.Public|BindingFlags.Static)??throw new InvalidDataException("Template factory missing.");
    var capacityField=schedulerType.GetField("_classCapacity",BindingFlags.Instance|BindingFlags.NonPublic)??throw new InvalidDataException("Class capacity missing.");
    var materialize=admissionMode?schedulerType.GetMethod("TryMaterializeLane",BindingFlags.Instance|BindingFlags.NonPublic):null;
    var materializeRole=admissionMode?schedulerType.GetNestedType("LaneMaterializationRole",BindingFlags.NonPublic):null;
    var replayFieldA=admissionMode?schedulerType.GetField("_currentReplayPhase",BindingFlags.Instance|BindingFlags.NonPublic):null;
    var historyFieldA=admissionMode?schedulerType.GetField("_previousPhaseLane",BindingFlags.Instance|BindingFlags.NonPublic):null;
    var micro=new StageBTestMicroOp();var assist=(MicroOp)RuntimeHelpers.GetUninitializedObject(typeof(AssistMicroOp));var stageRandom=new Random(719331);byte[] classes=[0,1,2,3,4,5,7,6,255];
    using var stageOutput=new StreamWriter(new FileStream(outputPath,FileMode.CreateNew,FileAccess.Write,FileShare.None),new UTF8Encoding(false));
    for(int i=0;i<12000;i++)
    {
        byte cls=classes[stageRandom.Next(classes.Length)];bool hit=stageRandom.Next(2)!=0,capacity=stageRandom.Next(2)!=0,allowed=stageRandom.Next(2)!=0,isAssist=stageRandom.Next(2)!=0,suppress=stageRandom.Next(2)!=0;
        byte remaining=(byte)stageRandom.Next(4);int injections=stageRandom.Next(2);bool classifiedValid=cls is 0 or 1 or 2 or 3 or 4 or 5;
        var cap=new SlotClassCapacityState { AluTotal=capacity?(byte)1:(byte)0,LsuTotal=capacity?(byte)1:(byte)0,DmaStreamTotal=capacity?(byte)1:(byte)0,MatrixTileStreamTotal=capacity?(byte)1:(byte)0,BranchControlTotal=capacity?(byte)1:(byte)0,SystemSingletonTotal=capacity?(byte)1:(byte)0 };
        if(stageACapacityMode||admissionMode)
        {
            cap=new SlotClassCapacityState { AluTotal=(byte)stageRandom.Next(5),AluOccupied=(byte)stageRandom.Next(6),LsuTotal=(byte)stageRandom.Next(3),LsuOccupied=(byte)stageRandom.Next(4),DmaStreamTotal=(byte)stageRandom.Next(2),DmaStreamOccupied=(byte)stageRandom.Next(3),MatrixTileStreamTotal=(byte)stageRandom.Next(2),MatrixTileStreamOccupied=(byte)stageRandom.Next(3),BranchControlTotal=(byte)stageRandom.Next(2),BranchControlOccupied=(byte)stageRandom.Next(3),SystemSingletonTotal=(byte)stageRandom.Next(2),SystemSingletonOccupied=(byte)stageRandom.Next(3) };
        }
        capacityField.SetValue(scheduler,cap);
        var budgetCapacity=new SlotClassCapacityState { AluTotal=remaining,LsuTotal=remaining,DmaStreamTotal=remaining,MatrixTileStreamTotal=remaining,BranchControlTotal=remaining,SystemSingletonTotal=remaining };
        var budget=new TemplateBudget(new ClassCapacityTemplate(budgetCapacity));object template=hit?create.Invoke(null,[budget])!:Activator.CreateInstance(templateType)!;
        byte pin=(byte)stageRandom.Next(3),pinned=(byte)stageRandom.Next(12),occupancy=(byte)stageRandom.Next(256),permitted=(byte)stageRandom.Next(256),donor=(byte)stageRandom.Next(256);
        bool replay=stageRandom.Next(2)!=0,stable=replay&&stageRandom.Next(2)!=0,opportunistic=stageRandom.Next(2)!=0;int previous=stageRandom.Next(-2,10);byte effectiveDonor=stable?(donor==0?(byte)1:donor):(byte)0;
        if(admissionMode){var history=(int[])historyFieldA!.GetValue(scheduler)!;Array.Fill(history,-1);if(cls<history.Length)history[cls]=previous;replayFieldA!.SetValue(scheduler,new ReplayPhaseContext(replay,1,0,1,stable?1UL:0UL,8,effectiveDonor,ReplayPhaseInvalidationReason.None));}
        var candidate=isAssist?assist:micro;candidate.Placement=new SlotPlacementMetadata {RequiredSlotClass=(SlotClass)cls,PinningKind=(SlotPinningKind)pin,PinnedLaneId=pinned};candidate.IsMemoryOp=suppress;candidate.VirtualThreadId=0;scheduler.SuppressLsu=suppress;
        proxy.Allowed=allowed;proxy.Calls=0;
        object?[] arguments=[candidate,default(BundleResourceCertificate4Way),default(SmtBundleMetadata4Way),default(BoundaryGuardState),template,0,injections,TypedSlotRejectReason.None,true,null];
        bool accepted=(bool)method.Invoke(scheduler,arguments)!;var reason=(byte)(TypedSlotRejectReason)arguments[7]!;
        var after=(TemplateBudget)budgetField.GetValue(arguments[4])!;int next=after.GetRemaining((SlotClass)cls);int before=hit&&classifiedValid?remaining:0;
        bool consumed=next<before;bool legalityEvaluated=proxy.Calls==1;bool outerEvaluated=legalityEvaluated&&allowed&&!isAssist;
        bool actualCapacity=cap.HasFreeCapacity((SlotClass)cls);
        bool outerAllowed=!suppress;int outerReason=suppress?(int)TypedSlotRejectReason.ScoreboardReject:0;
        string counters=stageACapacityMode||admissionMode?$"{cap.AluTotal:x2} {cap.AluOccupied:x2} {cap.LsuTotal:x2} {cap.LsuOccupied:x2} {cap.DmaStreamTotal:x2} {cap.DmaStreamOccupied:x2} {cap.BranchControlTotal:x2} {cap.BranchControlOccupied:x2} {cap.SystemSingletonTotal:x2} {cap.SystemSingletonOccupied:x2} {cap.MatrixTileStreamTotal:x2} {cap.MatrixTileStreamOccupied:x2}":(actualCapacity?"1":"0");
        if(admissionMode)
        {
            bool stageBEvaluated=accepted,defined=true;int lane=0;
            if(stageBEvaluated){object?[] bargs=[candidate,occupancy,0,TypedSlotRejectReason.None,Enum.ToObject(materializeRole!,opportunistic?0:1),permitted];try{accepted=(bool)materialize!.Invoke(scheduler,bargs)!;if(accepted)lane=(int)bargs[2]!;reason=(byte)(TypedSlotRejectReason)bargs[3]!;}catch(TargetInvocationException e) when(e.InnerException is ArgumentOutOfRangeException){defined=false;accepted=false;reason=0;}}
            byte nextOccupancy=accepted?(byte)(occupancy|(1<<lane)):occupancy;if(accepted)cap.IncrementOccupancy((SlotClass)cls);
            string nextCounters=$"{cap.AluOccupied:x2} {cap.LsuOccupied:x2} {cap.DmaStreamOccupied:x2} {cap.BranchControlOccupied:x2} {cap.SystemSingletonOccupied:x2} {cap.MatrixTileStreamOccupied:x2}";
            stageOutput.WriteLine($"{cls:x2} {(hit?1:0):x} {before:x2} {counters} {injections:x8} {(allowed?1:0):x} {(isAssist?1:0):x} {(outerAllowed?1:0):x} {outerReason:x2} {pin:x2} {pinned:x2} {occupancy:x2} {permitted:x2} {(opportunistic?1:0):x} {(stable?1:0):x} {effectiveDonor:x2} {(replay?1:0):x} {unchecked((uint)previous):x8} {(defined?1:0):x} {(accepted?1:0):x} {lane:x} {reason:x2} {next:x2} {(consumed?1:0):x} {(legalityEvaluated?1:0):x} {(outerEvaluated?1:0):x} {(stageBEvaluated?1:0):x} {nextOccupancy:x2} {nextCounters}");
        }
        else stageOutput.WriteLine($"{cls:x2} {(hit?1:0):x} {before:x2} {counters} {injections:x8} {(allowed?1:0):x} {(isAssist?1:0):x} {(outerAllowed?1:0):x} {outerReason:x2} {(accepted?1:0):x} {reason:x2} {next:x2} {(consumed?1:0):x} {(legalityEvaluated?1:0):x} {(outerEvaluated?1:0):x}");
    }
    Console.WriteLine("Compiled isolated model emitted 12000 Stage A control cases including LSU suppression.");return;
}
if(stageBMode)
{
    var scheduler=new MicroOpScheduler(); var schedulerType=typeof(MicroOpScheduler);
    var method=schedulerType.GetMethod("TryMaterializeLane",BindingFlags.Instance|BindingFlags.NonPublic) ?? throw new InvalidDataException("Stage B method missing.");
    var roleType=schedulerType.GetNestedType("LaneMaterializationRole",BindingFlags.NonPublic) ?? throw new InvalidDataException("Stage B role missing.");
    var replayField=schedulerType.GetField("_currentReplayPhase",BindingFlags.Instance|BindingFlags.NonPublic) ?? throw new InvalidDataException("Replay state missing.");
    var historyField=schedulerType.GetField("_previousPhaseLane",BindingFlags.Instance|BindingFlags.NonPublic) ?? throw new InvalidDataException("Replay history missing.");
    var history=(int[])historyField.GetValue(scheduler)!; var micro=new StageBTestMicroOp(); var stageRandom=new Random(213771);
    int[] previous=[int.MinValue,-2,-1,0,1,2,3,4,5,6,7,8,9,int.MaxValue]; byte[] classCodes=[0,1,2,3,4,5,7,6,255]; byte[] pinCodes=[0,1,2,255];
    using var stageOutput=new StreamWriter(new FileStream(outputPath,FileMode.CreateNew,FileAccess.Write,FileShare.None),new UTF8Encoding(false));
    for(int i=0;i<20000;i++)
    {
        byte cls=classCodes[stageRandom.Next(classCodes.Length)],pin=pinCodes[stageRandom.Next(pinCodes.Length)],pinned=(byte)stageRandom.Next(16),occupancy=(byte)stageRandom.Next(256),permitted=(byte)stageRandom.Next(256),donor=(byte)stageRandom.Next(256);
        bool active=stageRandom.Next(2)!=0, stable=active && stageRandom.Next(2)!=0, opportunistic=stageRandom.Next(2)!=0; int prev=previous[stageRandom.Next(previous.Length)];
        micro.Placement=new SlotPlacementMetadata { RequiredSlotClass=(SlotClass)cls,PinningKind=(SlotPinningKind)pin,PinnedLaneId=pinned };
        Array.Fill(history,-1); if(cls<history.Length) history[cls]=prev;
        replayField.SetValue(scheduler,new ReplayPhaseContext(active,1,0,1,stable?1UL:0UL,8,stable?(donor==0?(byte)1:donor):(byte)0,ReplayPhaseInvalidationReason.None));
        byte effectiveDonor=stable?(donor==0?(byte)1:donor):(byte)0;
        object?[] arguments=[micro,occupancy,0,TypedSlotRejectReason.None,Enum.ToObject(roleType,opportunistic?0:1),permitted];
        bool defined=true,accepted=false; int lane=0,reason=0;
        try { accepted=(bool)method.Invoke(scheduler,arguments)!; if(accepted) lane=(int)arguments[2]!; reason=(byte)(TypedSlotRejectReason)arguments[3]!; }
        catch(TargetInvocationException e) when(e.InnerException is ArgumentOutOfRangeException) { defined=false; }
        stageOutput.WriteLine($"{cls:x2} {pin:x2} {pinned:x2} {occupancy:x2} {permitted:x2} {(opportunistic?1:0):x} {(stable?1:0):x} {effectiveDonor:x2} {(active?1:0):x} {unchecked((uint)prev):x8} {(defined?1:0):x} {(accepted?1:0):x} {lane:x} {reason:x}");
    }
    Console.WriteLine("Compiled isolated model emitted 20000 Stage B cases."); return;
}
if (laneMode)
{
    using var laneOutput=new StreamWriter(new FileStream(outputPath,FileMode.CreateNew,FileAccess.Write,FileShare.None),new UTF8Encoding(false));
    int[] previous=[int.MinValue,-2,-1,0,1,2,3,4,5,6,7,8,9,int.MaxValue];
    for(int mask=0;mask<256;mask++) for(int active=0;active<2;active++) foreach(int prev in previous)
    {
        int lane=DeterministicLaneChooser.SelectWithReplayHint((byte)mask,active!=0,prev); bool valid=lane>=0;
        bool reused=valid && active!=0 && prev>=0 && prev<8 && lane==prev && (mask&(1<<prev))!=0;
        laneOutput.WriteLine(mask.ToString("x2")+" "+active.ToString("x")+" "+unchecked((uint)prev).ToString("x8")+" "+(valid?"1":"0")+" "+(valid?lane:0).ToString("x")+" "+(reused?"1":"0"));
    }
    Console.WriteLine("Compiled isolated model emitted 7168 replay lane chooser cases."); return;
}
if (slotClassMode)
{
    using var slotOutput=new StreamWriter(new FileStream(outputPath,FileMode.CreateNew,FileAccess.Write,FileShare.None),new UTF8Encoding(false));
    for(int code=0;code<256;code++)
    {
        bool valid=true; byte mask=0;
        try { mask=SlotClassLaneMap.GetLaneMask((SlotClass)code); } catch(ArgumentOutOfRangeException) { valid=false; }
        slotOutput.WriteLine(code.ToString("x2")+" "+(valid?"1":"0")+" "+mask.ToString("x2"));
    }
    Console.WriteLine("Compiled isolated model emitted all 256 slot-class masks."); return;
}
if (opcodeMode)
{
    using var opcodeOutput = new StreamWriter(new FileStream(outputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None), new UTF8Encoding(false));
    int[] counts = new int[5];
    for (int code = 0; code <= ushort.MaxValue; code++)
    {
        var instruction = new VLIW_Instruction { Word0 = (ulong)code << 48 };
        var slot = new RawSlot(0, instruction, (ushort)code, instruction.Word0, 0, 0, 0);
        bool success = OpcodeDescriptorLookup.TryLookup(in slot, out var descriptor, out var failure);
        int result = success ? (code == 0 ? 0 : 1) : failure?.Code switch { DecodeFailureCode.ProhibitedOpcode => 2, DecodeFailureCode.UnsupportedOpcode => 3,
            DecodeFailureCode.UnknownOpcode => 4, _ => throw new InvalidDataException("Unexpected opcode failure.") };
        if ((success && failure is not null) || (!success && (failure is null || failure.SlotIndex != 0 || failure.Field != "opcode")) ||
            (result == 1 && descriptor.Opcode != code)) throw new InvalidDataException("Unexpected opcode lookup contract.");
        counts[result]++; opcodeOutput.WriteLine(code.ToString("x4") + " " + result.ToString("x"));
    }
    Console.WriteLine("Compiled isolated model emitted all 65536 opcode outcomes: " + string.Join(",", counts)); return;
}
if (emptyMode || prefixMode)
{
    var method = typeof(DeclarativeDecoderPipeline).GetMethod("TryDecodeEmptySlot", BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidDataException("Empty-slot method missing.");
    var dma = (DmaStreamComputeDescriptor)RuntimeHelpers.GetUninitializedObject(typeof(DmaStreamComputeDescriptor));
    var accelerator = (AcceleratorCommandDescriptor)RuntimeHelpers.GetUninitializedObject(typeof(AcceleratorCommandDescriptor));
    using var guardOutput = new StreamWriter(new FileStream(outputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None), new UTF8Encoding(false));
    if (prefixMode)
    {
        void Emit(int length, int first, int second, int firstKind, int secondKind)
        {
            var words = new ulong[8, 2]; int dmaMask = 0, acceleratorMask = 0;
            void Set(int index, int kind)
            {
                if (index < 0) return;
                if (kind == 1) words[index, 1] = 1;
                if (kind == 2) dmaMask |= 1 << index;
                if (kind == 3) acceleratorMask |= 1 << index;
                if (kind == 4) words[index, 0] |= 1UL << 48;
            }
            Set(first, firstKind); Set(second, secondKind);
            var input = new VLIW_Instruction[length]; var metadata = new InstructionSlotMetadata[length];
            for (int i = 0; i < length; i++)
            {
                if (i < 8) { input[i].Word0 = words[i, 0]; input[i].Word1 = words[i, 1]; }
                metadata[i] = InstructionSlotMetadata.Default with { DmaStreamComputeDescriptor = (dmaMask & (1 << i)) != 0 ? dma : null,
                    AcceleratorCommandDescriptor = (acceleratorMask & (1 << i)) != 0 ? accelerator : null };
            }
            int outcome = length == 8 ? 0 : 3, stop = 0, failureKind = 0;
            if (length == 8)
            {
                var raw = RawBundleReader.Read(input);
                for (int i = 0; i < 8; i++)
                {
                    var slot = raw.Slots[i];
                    if (slot.Opcode != 0) { outcome = 2; stop = i; break; }
                    object?[] arguments = [slot, metadata[i], null, null];
                    if (!(bool)method.Invoke(null, arguments)!)
                    {
                        var failure = (DecodeFailure)arguments[3]!; outcome = 1; stop = i;
                        failureKind = failure.Code switch { DecodeFailureCode.BundleShape => 1, DecodeFailureCode.Sideband => 2, _ => throw new InvalidDataException("Unexpected prefix failure.") };
                        break;
                    }
                }
                if (outcome is 0 or 1)
                {
                    bool success = DeclarativeDecoderPipeline.TryDecodeBundle(input, new VliwBundleAnnotations(metadata), 0, 0, out _, out var failure);
                    if (success != (outcome == 0) || (outcome == 1 && (failure is null || failure.SlotIndex != stop ||
                        (failureKind == 1 ? failure.Code != DecodeFailureCode.BundleShape : failure.Code != DecodeFailureCode.Sideband))))
                        throw new InvalidDataException("Prefix differs from full bundle failure order.");
                }
            }
            var data = Enumerable.Range(0, 8).SelectMany(i => new[] { words[i, 0], words[i, 1] });
            guardOutput.WriteLine(length.ToString("x8") + " " + string.Join(" ", data.Select(v => v.ToString("x16"))) + " " +
                dmaMask.ToString("x2") + " " + acceleratorMask.ToString("x2") + " " + outcome.ToString("x") + " " + stop.ToString("x") + " " + failureKind.ToString("x"));
        }
        Emit(8, -1, -1, 0, 0);
        foreach (var length in new[] { 0, 7, 9 }) Emit(length, -1, -1, 0, 0);
        for (int a = 0; a < 8; a++) for (int b = 0; b < 8; b++) for (int ka = 1; ka <= 4; ka++) for (int kb = 1; kb <= 4; kb++) Emit(8, a, b, ka, kb);
        Console.WriteLine("Isolated compiled-model prefix oracle emitted 1028 directed cases; occupied slots defer.");
        return;
    }
    for (var pattern = 0; pattern < 5; pattern++) for (var sideband = 0; sideband < 4; sideband++)
    {
        ulong[] words = new ulong[4]; if (pattern != 0) words[pattern - 1] = 1;
        var instruction = new VLIW_Instruction { Word0 = words[0], Word1 = words[1], Word2 = words[2], Word3 = words[3] };
        var slot = new RawSlot(3, instruction, 0, words[0], words[1], words[2], words[3]);
        var metadata = InstructionSlotMetadata.Default with { DmaStreamComputeDescriptor = (sideband & 1) != 0 ? dma : null,
            AcceleratorCommandDescriptor = (sideband & 2) != 0 ? accelerator : null };
        object?[] arguments = [slot, metadata, null, null];
        var success = (bool)method.Invoke(null, arguments)!;
        var failure = arguments[3] as DecodeFailure;
        int kind = success ? 0 : failure?.Code switch { DecodeFailureCode.BundleShape => 1, DecodeFailureCode.Sideband => 2, _ => throw new InvalidDataException("Unexpected decoder failure.") };
        if (success != (failure is null) || (!success && (failure!.SlotIndex != 3 || failure.Field != (kind == 1 ? "empty-slot" : "DescriptorSideband"))))
            throw new InvalidDataException("Unexpected empty-slot failure contract.");
        guardOutput.WriteLine(string.Join(" ", words.Select(w => w.ToString("x16"))) + " " + ((sideband & 1) != 0 ? "1" : "0") + " " + ((sideband & 2) != 0 ? "1" : "0") + " " + kind.ToString("x"));
    }
    Console.WriteLine("Isolated compiled-model empty-slot oracle emitted 20 guard vectors; descriptor objects represent presence only.");
    return;
}
var random = new Random(912733);
using var output = new StreamWriter(new FileStream(outputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None), new UTF8Encoding(false));
foreach (var length in new[] { 0, 1, 7, 8, 9, 12 }) for (var i = 0; i < 128; i++)
{
    var words = new ulong[Math.Max(8, length) * 4];
    for (var n = 0; n < words.Length; n++) { var bytes = new byte[8]; random.NextBytes(bytes); words[n] = BinaryPrimitives.ReadUInt64LittleEndian(bytes); }
    if (length == 8) { var empty = i % 8; words[empty * 4] &= 0x0000ffffffffffffUL; if ((i / 8) % 2 == 0) for (var n = 0; n < 4; n++) words[empty * 4 + n] = 0; }
    var input = new VLIW_Instruction[length];
    for (var n = 0; n < length; n++) { input[n].Word0 = words[n * 4]; input[n].Word1 = words[n * 4 + 1]; input[n].Word2 = words[n * 4 + 2]; input[n].Word3 = words[n * 4 + 3]; }
    var values = new ulong[40]; bool valid = true;
    try
    {
        var result = RawBundleReader.Read(input);
        for (var n = 0; n < 8; n++) { var slot = result.Slots[n]; values[n * 5] = slot.Opcode; values[n * 5 + 1] = slot.Word0; values[n * 5 + 2] = slot.Word1; values[n * 5 + 3] = slot.Word2; values[n * 5 + 4] = slot.Word3; }
    }
    catch (ArgumentException) { valid = false; }
    output.WriteLine(length.ToString("x8") + " " + string.Join(" ", words.Take(32).Select(v => v.ToString("x16"))) + " " + (valid ? "1" : "0") + " " + string.Join(" ", values.Select(v => v.ToString("x16"))));
}
Console.WriteLine("Isolated compiled-model oracle emitted 768 vectors; invalid outputs unspecified.");

sealed class StageBTestMicroOp : MicroOp
{
    public override bool Execute(ref YAKSys_Hybrid_CPU.Processor.CPU_Core core) => throw new NotSupportedException();
    public override string GetDescription() => "Stage B placement test";
}

public class StageALegalityProxy : DispatchProxy
{
    public bool Allowed { get; set; }
    public int Calls { get; set; }
    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        if(method?.Name=="EvaluateSmtLegality") { Calls++; return new LegalityDecision(Allowed,RejectKind.None,CertificateRejectDetail.None,LegalityAuthoritySource.StructuralCertificate,false); }
        throw new NotSupportedException("Unexpected legality call: "+method?.Name);
    }
}
