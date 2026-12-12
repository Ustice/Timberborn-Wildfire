"""Check synthetic native save entries independently of the editor."""
import json
from pathlib import Path
import sys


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
    for name,clean,loaded,tainted in [
        ('source',0.399999976,False,False),
        ('bucket',0.199999973,True,False),
        ('shared',0.399999976,True,True),
    ]:
        intake,carrier=json.loads((folder/(name+'.json')).read_text())['Entities']
        assert intake['Template']=='Intake' and carrier['Template']=='Warden'
        ids=intake['Id'],carrier['Id']
        assert ids[0]!=ids[1] and identity in (None,ids)
        identity=ids
        assert intake['Components']=={
            'WaterInput':{'CleanWaterAmount':clean,'ContaminatedWaterAmount':0},
            'Wildfire.NaturalWaterOwnership':{'Version':1,'Tainted':tainted,'Owner':ids[0],'X':4,'Y':5,'Z':4},
        }
        stock={'Storage':{'Goods':[{'Good':'Water','Amount':1}]}}
        assert carrier['Components']==({'Inventory:Wildfire.WardenEquipment':stock} if loaded else {})
    print('Same intake and carrier. One bucket debited, ambiguous credit refused.')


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


if __name__=='__main__':
    if not __debug__:
        raise RuntimeError('Run with assertions enabled')
    audit(Path(sys.argv[1]))
    audit_water(Path(sys.argv[1]))
    worker,original=audit_delivery(Path(sys.argv[1]),'carrier.json','delivered.json')
    same,replacement=audit_delivery(Path(sys.argv[1]),'replacement.json','rerouted.json')
    assert same==worker and replacement!=original
    print('Both branches of the delivery matched one worker, one reserved depot and one final water each.')
