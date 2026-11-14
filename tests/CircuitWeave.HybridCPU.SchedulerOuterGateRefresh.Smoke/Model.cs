using System.Security.Cryptography;

sealed class Scenario
{
    private readonly Dictionary<string, ulong> _values = new(StringComparer.Ordinal);
    public Scenario() { foreach (PortSpec p in PortLayout.Inputs) _values[p.Name] = 0; }
    public void Set(string name, ulong value) => _values[name] = value;
    public ulong Get(string name) => _values[name];
    public Dictionary<string, ulong> ToMap() => new(_values, StringComparer.Ordinal);
}

sealed class Outcome(Dictionary<string, ulong> values)
{
    public Dictionary<string, ulong> ToMap() => new(values, StringComparer.Ordinal);
}

static class Model
{
    public static List<Scenario> BuildScenarios()
    {
        List<Scenario> result = [];
        Scenario Defaults()
        {
            Scenario s = new();
            s.Set("owner_valid", 1); s.Set("memory_issue_budget", 2); s.Set("read_issue_budget", 2); s.Set("write_issue_budget", 2);
            for (int vt = 0; vt < 4; vt++) s.Set($"free_slots{vt}", 8);
            for (int bank = 0; bank < 16; bank++) { SetBudget(s, "mem", bank, 2); SetBudget(s, "read", bank, 2); SetBudget(s, "write", bank, 2); }
            for (int c = 0; c < 4; c++) { s.Set($"c{c}_class_capacity_ok", 1); s.Set($"c{c}_legality_allowed", 1); s.Set($"c{c}_lane_available", 1); }
            return s;
        }
        void Add(Scenario s) => result.Add(s);
        Scenario capacityAndGlobalBudget = Defaults();
        capacityAndGlobalBudget.Set("live_count1", 7); capacityAndGlobalBudget.Set("free_slots1", 1);
        capacityAndGlobalBudget.Set("memory_issue_budget", 1); capacityAndGlobalBudget.Set("read_issue_budget", 1);
        SetBudget(capacityAndGlobalBudget, "mem", 3, 1); SetBudget(capacityAndGlobalBudget, "read", 3, 1);
        Candidate(capacityAndGlobalBudget, 0, true, true, true, true, false, 1, 3);
        Candidate(capacityAndGlobalBudget, 1, true, false, false, false, false, 2, 9);
        Candidate(capacityAndGlobalBudget, 2, true, true, true, true, false, 1, 3);
        Candidate(capacityAndGlobalBudget, 3, true, true, true, true, false, 2, 4);
        Add(capacityAndGlobalBudget);

        Scenario perBankAndNonMemory = Defaults();
        perBankAndNonMemory.Set("memory_issue_budget", 2); perBankAndNonMemory.Set("read_issue_budget", 2);
        SetBudget(perBankAndNonMemory, "mem", 5, 1); SetBudget(perBankAndNonMemory, "read", 5, 1);
        Candidate(perBankAndNonMemory, 0, true, false, false, false, false, 0, 2);
        Candidate(perBankAndNonMemory, 1, true, true, true, true, false, 2, 5);
        Candidate(perBankAndNonMemory, 2, true, true, true, true, false, 3, 5);
        Candidate(perBankAndNonMemory, 3, true, false, false, false, false, 3, 6);
        Add(perBankAndNonMemory);

        Scenario seedStoreBank = Defaults();
        seedStoreBank.Set("seed0_present", 1); seedStoreBank.Set("seed0_is_loadstore", 1); seedStoreBank.Set("seed0_is_store", 1); seedStoreBank.Set("seed0_vt", 0); seedStoreBank.Set("seed0_bank", 5);
        Candidate(seedStoreBank, 0, true, true, true, false, true, 0, 5);
        Candidate(seedStoreBank, 1, true, true, true, false, true, 1, 6);
        Candidate(seedStoreBank, 2, true, true, true, false, true, 2, 6);
        Candidate(seedStoreBank, 3, true, true, true, true, false, 3, 7);
        Add(seedStoreBank);

        Scenario rejectHoldsState = Defaults();
        rejectHoldsState.Set("memory_issue_budget", 1); rejectHoldsState.Set("read_issue_budget", 1);
        Candidate(rejectHoldsState, 0, true, true, true, true, false, 1, 1); rejectHoldsState.Set("c0_class_capacity_ok", 0);
        Candidate(rejectHoldsState, 1, true, true, true, true, false, 1, 1);
        Candidate(rejectHoldsState, 2, true, true, true, true, false, 2, 1);
        Candidate(rejectHoldsState, 3, true, false, false, false, false, 2, 2);
        Add(rejectHoldsState);

        Scenario invalidBankBypassesBankBudget = Defaults();
        invalidBankBypassesBankBudget.Set("memory_issue_budget", 1); invalidBankBypassesBankBudget.Set("read_issue_budget", 1);
        for (int b = 0; b < 16; b++) { SetBudget(invalidBankBypassesBankBudget, "mem", b, 0); SetBudget(invalidBankBypassesBankBudget, "read", b, 0); }
        Candidate(invalidBankBypassesBankBudget, 0, true, true, true, true, false, 1, 16);
        Candidate(invalidBankBypassesBankBudget, 1, true, true, true, true, false, 2, 16);
        Add(invalidBankBypassesBankBudget);

        Scenario negativeBankBypassesBankBudget = Defaults();
        negativeBankBypassesBankBudget.Set("memory_issue_budget", 1); negativeBankBypassesBankBudget.Set("read_issue_budget", 1);
        for (int b = 0; b < 16; b++) { SetBudget(negativeBankBypassesBankBudget, "mem", b, 0); SetBudget(negativeBankBypassesBankBudget, "read", b, 0); }
        Candidate(negativeBankBypassesBankBudget, 0, true, true, true, true, false, 1, -1);
        Add(negativeBankBypassesBankBudget);

        Scenario bankPending = Defaults(); Candidate(bankPending, 0, true, true, false, false, false, 1, 3, bankPending: true); Add(bankPending);
        Scenario lsuSuppressed = Defaults(); lsuSuppressed.Set("suppress_lsu", 1); Candidate(lsuSuppressed, 0, true, true, false, false, false, 1, 3); Add(lsuSuppressed);
        Scenario speculativeBlocked = Defaults(); speculativeBlocked.Set("spec_enabled", 1); speculativeBlocked.Set("spec_budget_zero", 1); speculativeBlocked.Set("owner_vt", 0); Candidate(speculativeBlocked, 0, true, true, false, false, false, 1, 3); Add(speculativeBlocked);

        Random random = new(20261114);
        for (int n = 0; n < 512; n++)
        {
            Scenario s = Defaults();
            s.Set("suppress_lsu", (ulong)random.Next(2)); s.Set("spec_enabled", (ulong)random.Next(2)); s.Set("spec_budget_zero", (ulong)random.Next(2)); s.Set("owner_valid", (ulong)random.Next(2)); s.Set("owner_vt", (ulong)random.Next(4));
            for (int vt = 0; vt < 4; vt++) { s.Set($"live_count{vt}", (ulong)random.Next(9)); s.Set($"free_slots{vt}", (ulong)random.Next(9)); }
            s.Set("memory_issue_budget", (ulong)random.Next(3)); s.Set("read_issue_budget", (ulong)random.Next(3)); s.Set("write_issue_budget", (ulong)random.Next(3));
            foreach (string type in new[] { "mem", "read", "write" }) for (int bank = 0; bank < 16; bank++) SetBudget(s, type, bank, random.Next(3));
            for (int seed = 0; seed < 8; seed++)
            {
                bool ls = random.Next(5) == 0, load = ls && random.Next(2) == 0, store = ls && !load;
                int bank = Bank(random);
                s.Set($"seed{seed}_present", (ulong)(random.Next(5) == 0 ? 1 : 0)); s.Set($"seed{seed}_is_loadstore", (ulong)(ls ? 1 : 0)); s.Set($"seed{seed}_is_load", (ulong)(load ? 1 : 0)); s.Set($"seed{seed}_is_store", (ulong)(store ? 1 : 0)); s.Set($"seed{seed}_vt", (ulong)random.Next(4)); s.Set($"seed{seed}_bank", BankBits(bank));
            }
            for (int c = 0; c < 4; c++)
            {
                int kind = random.Next(4); bool memory = kind != 0, ls = kind >= 2, load = ls && kind == 2, store = ls && kind == 3; int bank = Bank(random);
                Candidate(s,c,random.Next(5)!=0,memory,ls,load,store,random.Next(4),bank,random.Next(8)==0);
                s.Set($"c{c}_class_capacity_ok", (ulong)(random.Next(8)==0 ? 0 : 1)); s.Set($"c{c}_legality_allowed", (ulong)(random.Next(8)==0 ? 0 : 1)); s.Set($"c{c}_lane_available", (ulong)(random.Next(8)==0 ? 0 : 1));
            }
            Add(s);
        }
        return result;
    }

    public static Outcome Evaluate(Scenario s)
    {
        int[] count = new int[4], capacity = new int[4];
        for (int vt=0;vt<4;vt++) { int live=(int)s.Get($"live_count{vt}"), free=(int)s.Get($"free_slots{vt}"); count[vt]=Math.Clamp(live,0,8); capacity[vt]=Math.Clamp(live+free,0,8); }
        int[] memConsumed=new int[16], readConsumed=new int[16], writeConsumed=new int[16];
        int total=(int)s.Get("memory_issue_budget"), read=(int)s.Get("read_issue_budget"), write=(int)s.Get("write_issue_budget"); ushort storeMask=0;
        void Consume(bool ls,bool load,bool store,int vt,int bank)
        {
            if(!ls)return;
            if(count[vt]<8)count[vt]++;
            if(total>0)total--;
            if((uint)bank<16){if(memConsumed[bank]<3)memConsumed[bank]++;}
            if(load){if(read>0)read--;if((uint)bank<16&&readConsumed[bank]<3)readConsumed[bank]++;}
            if(store){if(write>0)write--;if((uint)bank<16&&writeConsumed[bank]<3)writeConsumed[bank]++;if((uint)bank<16)storeMask|=(ushort)(1<<bank);}
        }
        for(int seed=0;seed<8;seed++)if(s.Get($"seed{seed}_present")!=0)Consume(s.Get($"seed{seed}_is_loadstore")!=0,s.Get($"seed{seed}_is_load")!=0,s.Get($"seed{seed}_is_store")!=0,(int)s.Get($"seed{seed}_vt"),SignedBank(s.Get($"seed{seed}_bank")));
        Dictionary<string,ulong> output=new(StringComparer.Ordinal); bool[] accepted=new bool[4]; int[] vts=new int[4];
        for(int c=0;c<4;c++)
        {
            string p=$"c{c}_"; int vt=(int)s.Get(p+"vt"), bank=SignedBank(s.Get(p+"bank")); vts[c]=vt;
            bool memory=s.Get(p+"is_memory")!=0, ls=s.Get(p+"is_loadstore")!=0, load=s.Get(p+"is_load")!=0, store=s.Get(p+"is_store")!=0, bankNonnegative=s.Get(p+"bank_nonnegative")!=0;
            bool capacityReject=(s.Get("suppress_lsu")!=0&&memory)||(memory&&count[vt]>=capacity[vt]);
            bool bankReject=(memory&&bankNonnegative&&s.Get(p+"bank_pending")!=0)||(store&&bankNonnegative&&(uint)bank<16&&(storeMask&(1<<bank))!=0);
            int memBudget=Budget(s,"mem",bank), readBudget=Budget(s,"read",bank), writeBudget=Budget(s,"write",bank);
            bool bankValid=(uint)bank<16;
            bool shared=total>0&&(!bankValid||memConsumed[bank]<memBudget);
            bool directional=load?(read>0&&(!bankValid||readConsumed[bank]<readBudget)):store?(write>0&&(!bankValid||writeConsumed[bank]<writeBudget)):true;
            bool hardwareReject=ls&&!(shared&&directional);
            bool specReject=s.Get("spec_enabled")!=0&&memory&&s.Get("owner_valid")!=0&&vt!=(int)s.Get("owner_vt")&&s.Get("spec_budget_zero")!=0;
            bool outer=!(capacityReject||bankReject||hardwareReject||specReject);
            bool duplicate=Enumerable.Range(0,c).Any(prev=>accepted[prev]&&vts[prev]==vt);
            bool commit=s.Get(p+"present")!=0&&!duplicate&&s.Get(p+"class_capacity_ok")!=0&&s.Get(p+"legality_allowed")!=0&&outer&&s.Get(p+"lane_available")!=0;
            accepted[c]=commit;
            output[p+"outer_allowed"]=(ulong)(outer?1:0);output[p+"reject_scoreboard"]=(ulong)(capacityReject?1:0);output[p+"reject_bank_pending"]=(ulong)(bankReject?1:0);output[p+"reject_hardware_budget"]=(ulong)(hardwareReject?1:0);output[p+"reject_speculation_budget"]=(ulong)(specReject?1:0);output[p+"duplicate_vt"]=(ulong)(duplicate?1:0);output[p+"accepted"]=(ulong)(commit?1:0);
            if(commit)Consume(ls,load,store,vt,bank);
        }
        for(int vt=0;vt<4;vt++)output[$"final_projected_count{vt}"]=(ulong)count[vt];
        output["final_memory_issue_budget"]=(ulong)total;output["final_read_issue_budget"]=(ulong)read;output["final_write_issue_budget"]=(ulong)write;output["final_store_bank_mask"]=storeMask;
        return new Outcome(output);
    }

    private static int Budget(Scenario s,string family,int bank)
    {
        if((uint)bank>=16)return 0;
        ulong two=s.Get(family+"_two_mask"),one=s.Get(family+"_one_mask");
        return ((two>>bank)&1)!=0?2:((one>>bank)&1)!=0?1:0;
    }
    private static void SetBudget(Scenario s,string family,int bank,int budget)
    {
        string one=family+"_one_mask",two=family+"_two_mask";ulong oneBits=s.Get(one),twoBits=s.Get(two),bit=1UL<<bank;
        if(budget>=1)oneBits|=bit;else oneBits&=~bit;if(budget>=2)twoBits|=bit;else twoBits&=~bit;s.Set(one,oneBits);s.Set(two,twoBits);
    }
    private static void Candidate(Scenario s,int c,bool present,bool memory,bool ls,bool load,bool store,int vt,int bank,bool bankPending=false)
    {
        string p=$"c{c}_";s.Set(p+"present",(ulong)(present?1:0));s.Set(p+"is_memory",(ulong)(memory?1:0));s.Set(p+"is_loadstore",(ulong)(ls?1:0));s.Set(p+"is_load",(ulong)(load?1:0));s.Set(p+"is_store",(ulong)(store?1:0));s.Set(p+"vt",(ulong)vt);s.Set(p+"bank",BankBits(bank));s.Set(p+"bank_nonnegative",(ulong)(bank>=0?1:0));s.Set(p+"bank_pending",(ulong)(bankPending?1:0));s.Set(p+"class_capacity_ok",1);s.Set(p+"legality_allowed",1);s.Set(p+"lane_available",1);
    }
    private static int Bank(Random r)=>r.Next(12) switch{0=>-1,1=>16,2=>31,_=>r.Next(16)};
    private static ulong BankBits(int bank)=>bank<0?uint.MaxValue:(ulong)(uint)bank;
    private static int SignedBank(ulong bank)=>unchecked((int)(uint)bank);
}
