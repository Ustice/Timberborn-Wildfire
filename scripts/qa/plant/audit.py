"""Check all six synthetic native save entries independently of the editor."""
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


if __name__=='__main__':
    if not __debug__:
        raise RuntimeError('Run with assertions enabled')
    audit(Path(sys.argv[1]))
