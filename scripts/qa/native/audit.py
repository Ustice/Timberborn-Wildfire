"""Check synthetic native save entries independently of the editor."""
import json
import struct
from pathlib import Path
import sys
import os
from zipfile import ZipFile


def read(file):
    world=json.loads(file.read_text())
    tree,worker=world['Entities']
    assert tree['Template']=='Pine' and worker['Template']=='Worker'
    assert tree['Id']!=worker['Id']
    return (tree['Id'],worker['Id']),tree['Components'],worker['Components']


def audit(folder):
    for name,logs in [('Control',2),('Burned',1),('Committed',2)]:
        ids,tree,worker=read(folder/(name+'.json'))
        expected={}
        if name!='Control':
            expected['LivingNaturalResource']={'IsDead':True}
        if name=='Burned':
            expected['Wildfire.PlantRemainderV1:Cuttable']={'Good':'Log','Amount':1,'Capacity':2}
        assert tree==expected
        amount={'Good':'Log','Amount':logs}
        assert worker=={'YielderRemover':{'ReservedYielder':ids[0]+':Cuttable','ReservedYield':amount}}
        after,stump,hands=read(folder/(name+'-cut.json'))
        assert after==ids
        assert stump=={'LivingNaturalResource':{'IsDead':True},'Yielder:Cuttable':{'Yield':{'Good':'Log','Amount':0}}}
        assert hands=={'GoodCarrier':{'CarriedGood':{'GoodAmount':amount,'Type':'Uncountable'}}}
    print('Three reservations matched their original pines and final cargo. All three stumps were empty.')


def audit_water(folder):
    identity=None
    def single(value):
        return struct.unpack('<f', struct.pack('<f', value))[0]
    for name,loaded,tainted in [('source',False,False), ('bucket',True,False), ('shared',True,True)]:
        depth, = struct.unpack('<f', (folder/(name+'.json.depth')).read_bytes())
        intake,carrier=json.loads((folder/(name+'.json')).read_text())['Entities']
        assert intake['Template']=='Intake' and carrier['Template']=='Warden'
        ids=intake['Id'],carrier['Id']
        assert ids[0]!=ids[1] and identity in (None,ids)
        identity=ids
        clean = intake['Components']['WaterInput']['CleanWaterAmount']
        if name == 'source':
            original_depth = depth
            assert .2 <= single(clean) < .200001
        elif name == 'bucket':
            assert depth == original_depth and 0 <= single(clean) < .000001
        else:
            assert depth < original_depth and .2 <= single(clean) < .200001
        assert single(clean) == single(1 - depth - (single(.2) if loaded else 0))
        assert intake['Components']=={
            'WaterInput':{'CleanWaterAmount':clean,'ContaminatedWaterAmount':0},
            'Wildfire.NaturalWaterOwnership':{'Version':1,'Tainted':tainted,'Owner':ids[0],'X':4,'Y':5,'Z':4},
        }
        stock={'Storage':{'Goods':[{'Good':'Water','Amount':1}]}}
        assert carrier['Components']==({'Inventory:Wildfire.WardenEquipment':stock} if loaded else {})
    print('Same intake and carrier. One bucket debited, ambiguous credit refused.')


def audit_supply_choice(folder):
    sys.path.append(str(Path(__file__).resolve().parents[1] / "season"))
    from bell_water import audit_water

    for name in ("clean", "tainted", "shallow"):
        rows = (folder / f"water-{name}.txt").read_text().splitlines()
        tank = rows[0].split()[1]
        natural = name == "clean"
        flow = audit_water(rows, {tank: 16}, {tank: 16 if natural else 15}, allow_tank=True)
        (worker, source), = flow.pickups
        assert source == ("-" if natural else tank) and not flow.carried
        assert flow.throws == {worker: 1} and not flow.deposits
    print("Three volunteer throws matched two tank withdrawals and one natural credit.")


def audit_tank_pickup(folder):
    def read_trip(name):
        entities = json.loads((folder / f'tank-{name}.json').read_text())['Entities']
        worker, donor, bell, tank = entities
        assert [e['Template'] for e in entities] == ['Bucket', 'Workplace', 'Bell', 'Tank']
        assert bell['Components']['Wildfire.FireBell']['AllowTankWater'] is True
        c = worker['Components']
        task = c['Wildfire.BorrowedDutyExecutor']
        assert task['Bell'] == bell['Id'] and task['Donor'] == donor['Id']
        assert 'Shore' not in task and 'Intake' not in task
        recovery = c['Wildfire.BorrowedReturn']
        assert recovery['Assigned'] and recovery['Destination'] == tank['Id'] + ':Stockpile'
        water = tank['Components']['Inventory:Stockpile']['Storage']['Goods']
        carried = c.get('Inventory:Wildfire.WardenEquipment', {}).get('Storage', {}).get('Goods', [])
        if name == 'pickup':
            assert task['Phase'] == 4 and task['BackupTank'] == recovery['Destination']
            assert task['TankAccess'] == task['Destination'] == {'X': 1.5, 'Y': 1, 'Z': 1.5}
            assert not carried
        else:
            assert task['Phase'] == 6 and 'BackupTank' not in task and 'TankAccess' not in task
            assert carried == [{'Good': 'Water', 'Amount': 1}]
        assert water == [{'Good': 'Water', 'Amount': 30 - len(carried)}]
        return [e['Id'] for e in entities], task['FireCell']

    assert read_trip('pickup') == read_trip('bucket')
    print('One volunteer moved a single water from the saved tank and cleared the pickup plan.')


def audit_overflow(folder):
    def check(name, returning):
        entities = json.loads((folder / f'overflow-{name}.json').read_text())['Entities']
        worker, donor, bell, spare = entities
        assert [e['Template'] for e in entities] == ['Bucket', 'Workplace', 'Bell', 'Spare']
        assert bell['Components']['Wildfire.FireBell']['AllowTankWater'] is False
        for entity, key, amount in [(worker, 'WardenEquipment', 1), (bell, 'BucketReturns', 3), (spare, 'BucketReturns', 2)]:
            stock = entity['Components']['Inventory:Wildfire.' + key]['Storage']['Goods']
            assert stock == [{'Good': 'Water', 'Amount': amount}]
        components = worker['Components']
        recovery = components['Wildfire.BorrowedReturn']
        assert recovery['Assigned'] and recovery['Destination'] == spare['Id'] + ':Wildfire.BucketReturns'
        task = components['Wildfire.BorrowedDutyExecutor']
        assert task['ReturnOnly'] == returning and task['WaterSortie'] != returning
        if returning:
            assert task['ReturnInventory'] == recovery['Destination']
        else:
            assert task['Bell'] == bell['Id'] and task['Donor'] == donor['Id']
        return [e['Id'] for e in entities]

    assert check('loaded', False) == check('returning', True)
    print('A paid shore bucket kept its second bell destination through recall and reload.')


def audit_bypass(folder):
    def checkpoint(name):
        return json.loads((folder / f'bucket-{name}.json').read_text())['Entities']

    moving, bend = checkpoint('moving'), checkpoint('bend')
    assert bend == checkpoint('again'), 'An immediate second save changed the trip'
    assert [e['Id'] for e in moving] == [e['Id'] for e in bend]
    carrier, workplace, bell = moving
    assert len({carrier['Id'], workplace['Id'], bell['Id']}) == 3

    def loaded(entities):
        c = entities[0]['Components']
        duty = c['Wildfire.BorrowedDutyExecutor']
        assert duty['Bell'] == bell['Id'] and duty['Donor'] == workplace['Id']
        assert duty['Rerouted'] and duty['Hours'] == c['Bench']['Hours']
        assert 'Intake' not in duty and 'Shore' not in duty
        assert c['Inventory:Wildfire.WardenEquipment']['Storage']['Goods'] == [{'Good':'Water','Amount':1}]
        assignment = c['Wildfire.BorrowedReturn']
        assert assignment['Assigned'] and assignment['Destination'] == workplace['Id'] + ':Depot'
        return duty

    before, after = loaded(moving), loaded(bend)
    assert before['Hours'] < after['Hours'] < carrier['Components']['Bench']['ControlArrival']
    assert before['FireCell'] == after['FireCell'] and before['Approach'] == after['Approach']
    assert before['FirstBend'] != before['SecondBend'] == after['FirstBend']
    assert 'SecondBend' not in after
    print('One loaded volunteer preserved custody, target and remaining turns across both saves.')


def audit_delivery(folder, source, destination):
    held,depot=json.loads((folder/source).read_text())['Entities']
    done,stock=json.loads((folder/destination).read_text())['Entities']
    for before,after,kind in [(held,done,'Carrier'),(depot,stock,'Depot')]:
        assert before['Id']==after['Id'] and before['Template']==after['Template']==kind
    assert held['Id']!=depot['Id'] and depot['Components']=={}
    water={'Good':'Water','Amount':1}
    root={'RunningBehavior':held['Id']+':CarryRootBehavior','TimestampedBehaviorLog':[]}
    assert held['Components']=={
        'GoodCarrier':{'CarriedGood':{'GoodAmount':water,'Type':'Available'}},
        'GoodReserver':{'CapacityReservation':{'Inventory':depot['Id']+':Depot','GoodAmount':water,
                                              'FixedAmount':True,'ConsumeGood':False}},
        'BehaviorManager':dict(root,ReturnToBehavior=False,RunningExecutorId='WildfireCarryEmergencyExecutor',
                               RunningExecutorElapsedTime=0.6),
        'Wildfire.CarryEmergency':{'Version':1,'Phase':2,'Reason':2,'Hours':0.25},
    }
    assert done['Components']=={'BehaviorManager':dict(root,ReturnToBehavior=True)}
    assert stock['Components']=={'Inventory:Depot':{'Storage':{'Goods':[water]}}}
    return held['Id'],depot['Id']


def validate_stock(entities, names, amounts):
    assert [e['Template'] for e in entities]==names and len(entities)==len(amounts)
    ids=[e['Id'] for e in entities]
    assert len(set(ids))==len(ids)
    for e,name,amount in zip(entities,names,amounts):
        key='Inventory:'+('Wildfire.WardenEquipment' if name=='Warden' else name)
        stock={key:{'Storage':{'Goods':[{'Good':'Water','Amount':amount}]}}}
        assert e['Components']==(stock if amount else {})
    return ids


def audit_relay(folder):
    def entities(name):
        return json.loads((folder/(name+'.json')).read_text())['Entities']
    intake,first=entities('bucket')
    crew=None
    for step,name in enumerate(['middle','last'],1):
        saved,*workers=entities(name)
        assert intake==saved and workers[0]['Id']==first['Id']
        ids=validate_stock(workers,['Warden']*3,[int(i==step) for i in range(3)])
        assert intake['Id'] not in ids and crew in (None,ids)
        crew=ids
    print('Two handoffs preserved one water and the original intake credit.')


def audit_brigade(folder):
    traces={}
    crew=None
    for name,stop in [('brigade',15),('finish',30),('protect',20),('recall',12)]:
        rows=[list(map(int,row.split(','))) for row in (folder/(name+'.csv')).read_text().splitlines()]
        if name=='recall':
            expected=[[15+i]+[0]*i+[1]*(3-i)+[12] for i in range(4)]
        else:
            rounds=range(16) if name=='brigade' else range(15,stop+4)
            expected=[[30-min(t,stop)]+[int(1<=t-i<=stop) for i in range(3)]+[max(t-3,0)] for t in rounds]
        assert rows==expected,name
        supply,a,b,c,received=rows[-1]
        entities=json.loads((folder/(name+'.json')).read_text())['Entities']
        ids=validate_stock(entities,['Supply','Receiver']+['Warden']*3,[supply,received,a,b,c])
        assert crew in (None,ids)
        crew=ids
        traces[name]=rows
    print('All three branches accounted for every water at every transfer and restart.')
    return traces


def audit_storage(folder):
    modes = {
        'Accept': {},
        'Empty': {'Emptiable': {'IsMarkedForEmptying': True, 'StatusIsActive': True}},
        'Obtain': {'GoodObtainer': {'IsObtaining': True}},
        'Supply': {'GoodSupplier': {'IsSupplying': True}},
    }
    rows = json.loads((folder / 'storage.json').read_text())['Entities']
    actual = {row['Template']: row['Components'] for row in rows}
    assert len(actual) == len(rows) == 32
    for good in ('Water', 'Log', 'Gear', 'unset'):
        for priority in (False, True):
            for mode, settings in modes.items():
                name = f'Storage-{good}-{priority}-{mode}'
                expected = settings.copy()
                if good != 'unset':
                    expected['SingleGoodAllower'] = {'AllowedGood': good}
                if priority:
                    expected['HaulPrioritizable'] = {'Prioritized': True}
                assert actual[name] == expected, name
    print('All 32 storage preferences matched the native save fields.')


def verify_speed():
    assets=Path(os.environ['TIMBERBORN_MANAGED']).parent/'StreamingAssets/Modding/Blueprints.zip'
    with ZipFile(assets) as files:
        spec=json.loads(files.read('Characters/Beaver/BeaverAdult.blueprint.json'))['WalkerSpeedManagerSpec']
    assert spec=={'BaseWalkingSpeed':2.7,'BaseSlowedSpeed':1.35}


def audit_warden(folder):
    identities = None
    water = {"Good": "Water", "Amount": 1}
    stock = {"Storage": {"Goods": [water]}}
    west = {"X": 2.5, "Y": 1, "Z": 4.5}
    door = dict(west, X=.5)
    for phase, code in (("Fetching", 1), ("Approaching", 2), ("AwaitingApplication", 4), ("Returning", 5)):
        worker, post = json.loads((folder / f"warden-{phase}.json").read_text())["Entities"]
        assert (worker["Template"], post["Template"]) == ("Worker", "Post")
        current = worker["Id"], post["Id"]
        assert current[0] != current[1] and identities in (None, current)
        identities = current
        parts = worker["Components"]
        fetching = phase == "Fetching"
        assert parts["Wildfire.WardenExecutor"] == {
            "Phase": code, "Hours": .01 if fetching else 0, "Station": post["Id"] + ":WardenStation",
            "Cell": 283, "Approach": west, "Destination": door if fetching else west
        }
        claim = {"Inventory": post["Id"] + ":Station", "GoodAmount": water, "FixedAmount": True, "ConsumeGood": False}
        assert parts.get("GoodReserver") == ({"StockReservation": claim} if fetching else None)
        assert post["Components"] == ({"Inventory:Station": stock} if fetching else {})
        assert parts.get("Inventory:Wildfire.WardenEquipment") == (stock if code in (2, 4) else None)
    worker, post = json.loads((folder / "lane-Approaching.json").read_text())["Entities"]
    assert (worker["Template"], post["Template"]) == ("Worker", "Post")
    assert not post["Components"]
    parts = worker["Components"]
    position = parts["Bench"]["Position"]
    assert 3 <= position["X"] < 4 and position["Y"] == 1 and position["Z"] == 5.5
    assert "GoodReserver" not in parts and parts["Inventory:Wildfire.WardenEquipment"] == stock
    stop = dict(west, X=6.5)
    assert parts["Wildfire.WardenExecutor"] == {
        "Phase": 2, "Hours": .01, "Station": post["Id"] + ":WardenStation",
        "Cell": 287, "Approach": stop, "Destination": stop
    }
    print("Mid-detour save held one water and the final spray destination.")
    print("One Warden reservation, refill, pending spray and settled return matched across four saves.")


if __name__=='__main__':
    if not __debug__:
        raise RuntimeError('Run with assertions enabled')
    audit(Path(sys.argv[1]))
    audit_water(Path(sys.argv[1]))
    audit_bypass(Path(sys.argv[1]))
    audit_tank_pickup(Path(sys.argv[1]))
    audit_overflow(Path(sys.argv[1]))
    audit_supply_choice(Path(sys.argv[1]))
    audit_warden(Path(sys.argv[1]))
    audit_storage(Path(sys.argv[1]))
    from course import audit_courses
    audit_courses(Path(sys.argv[1]))
    verify_speed()
    audit_relay(Path(sys.argv[1]))
    audit_brigade(Path(sys.argv[1]))
    worker,original=audit_delivery(Path(sys.argv[1]),'carrier.json','delivered.json')
    same,replacement=audit_delivery(Path(sys.argv[1]),'replacement.json','rerouted.json')
    assert same==worker and replacement!=original
    print('Both branches of the delivery matched one worker, one reserved depot and one final water each.')
