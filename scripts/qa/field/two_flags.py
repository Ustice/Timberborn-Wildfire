"""Check both flags, the original assignment and the work after the alarm."""
import re
from math import dist


def require(ok, message):
    if not ok:
        raise ValueError(message)


def verify(log, rows, actor, trip, mode):
    require(mode in ('pair','busy'), 'Unknown flag fixture')
    offers = re.findall(r'^RUNNER offer 44 home=\(25\.50, 4\.00, (\d+)\.50\) workers=1$', log, re.M)
    require(len(re.findall(r'^RUNNER offer ',log,re.M))==2, 'Duplicate or missing offers')
    require(sorted(offers)==['15','23'], 'Expected two staffed flags')
    post = trip['post']
    donor = f"RUNNER donor {trip['accepted']} home=(25.50, 4.00, {post-1}.50)"
    require([r for r in log.splitlines() if r.startswith('RUNNER donor ')]==[donor], 'Wrong donor')
    expected = 2 if mode=='busy' else 1
    require(log.count('RUNNER early timber cut')==expected, 'Incorrect number of early cuts')
    for y, stock in ((16,'flag'),(24,'north')):
        job = [r for r in rows if r['post']==str(y)]
        require([int(r['step']) for r in job]==list(range(4,3201,4)), 'Missing flag history')
        worker, = {r['beaver'] for r in job}
        require((worker==actor)==(post==y), 'Claim came from the wrong workplace')
        at = {int(r['step']): r for r in job}
        # Compare both hands and the actual receiving inventory. The workers
        # return independently, sometimes to a flag that already holds timber.
        for step, r in at.items():
            require(r['logs'] in ('0','2'), 'Partial log load')
            loaded = worker==actor and trip['pickup'] < step <= trip['pour']
            require(int(r['water'])==int(loaded), 'Unmatched water in hands')
            if loaded:
                require(r['logs']=='0', 'Double load')
        later = [t for t, r in at.items() if t>trip['mark'] and r['logs']=='2']
        require(later and later==list(range(later[0],later[-1]+4,4)), 'Missing timber job')
        end = later[-1]+4
        require(all(at[t]['slowed']=='1' for t in later), 'Full speed while loaded')
        require(at[end]['logs']=='0' and int(at[end][stock])==int(at[later[0]][stock])+2,
                'Missing flag deposit')
        require(dist((float(at[end]['x']),float(at[end]['y'])),(-.5,y+.1))<.3,
                'Logs did not reach the flag')
        if worker==actor:
            require((later[0],end)==(trip['resumed'],trip['delivered']), 'Wrong logging recovery')
        trip[stock+'Delivery'] = end
        early = [t for t, r in at.items() if t<=trip['mark'] and r['logs']=='2']
        if not early:
            require(mode=='pair', 'Expected an ordinary haul before the fire response')
            continue
        require(early==list(range(early[0],early[-1]+4,4)) and all(at[t]['slowed']=='1' for t in early),
                'Interrupted early haul')
        done = early[-1]+4
        require(at[done]['logs']=='0' and int(at[done][stock])==int(at[early[0]][stock])+2,
                'Original logs not delivered')
        # The sample is before native job decisions. A deposit and a
        # newly accepted walk can happen in the same tick. Prove arrival
        # while loaded and a matching stock increase at the next reading.
        arrival = at[early[-1]]
        require(dist((float(arrival['x']),float(arrival['y'])),(-.5,y+.1))<.3,
                'Original logs did not reach their own flag')
        if worker==actor:
            require(done<=trip['accepted']+4 and done<trip['pickup'],
                    'Dispatch preempted the original logging job')
        if mode=='busy' and worker!=actor:
            require(trip['accepted'] in early and trip['pickup']+4 in early,
                    'Expected timber in transit during dispatch and water transport')
            trip['busyPost']=y
        trip[stock+'Load']=early[0]
        trip[stock+'Drop']=done
    require(sum(k in trip for k in ['flagLoad','northLoad'])==expected, 'Missing early delivery')
