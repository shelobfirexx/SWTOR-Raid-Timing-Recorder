import datetime as dt
import io
import unittest
import zipfile
from check_ready import classify,evaluate,utc

class Cases(unittest.TestCase):
    def setUp(self):
        self.act={'event_utc':'2026-01-01T00:00:01.500Z','button_id':'B01','queue_ms':'500'}
        self.t=utc('2026-01-01T00:00:01.000Z')
        self.at=lambda ms:self.t+dt.timedelta(milliseconds=ms)
        self.span=[(self.at(-900),self.at(600),5)]
    def verify(self,predicted,offsets):
        self.assertEqual(classify(self.act,self.at(-20),self.at(20),self.span,[self.at(x) for x in offsets])[0],predicted)
    def test_summary(self):
        self.act['timing_only']='1'
        self.verify('summary_only',[])
    def test_clear(self):self.verify('inside_all_queue_windows',[-400,-300,300])
    def test_empty(self):self.verify('no_match_observed',[])
    def test_boundary(self):self.verify('timing_ambiguous',[-490,-1,24])
    def test_post(self):self.verify('only_seen_after_latest_ready',[40,60])
    def test_absent(self):
        self.act['button_id']=''
        self.verify('unknown_binding',[])
    def test_partial(self):
        self.span=[]
        self.verify('partial_coverage',[-200])
    def test_clock(self):
        self.act['method']='clock_conflict'
        self.verify('clock_conflict',[-100])
    def test_queue(self):
        self.act['queue_ms']='0'
        self.verify('zero_queue',[10])
        self.act['queue_ms']=''
        self.verify('unknown_queue',[10])
    def test_end_to_end(self):
        archive=io.BytesIO()
        with zipfile.ZipFile(archive,'w') as z:
            z.writestr('presses.csv','fight,setup,button_id,press_utc\n1,1,B01,2026-01-01T00:00:00.800Z\n')
            z.writestr('coverage.csv','fight,setup,part,actor_id,start_utc,end_utc,max_poll_gap_ms\n1,1,p,123,2026-01-01T00:00:00Z,2026-01-01T00:00:02Z,5\n')
            z.writestr('press_evidence.csv','fight,setup,part,line,actor_id,ability_id,button_id,method,event_utc,queue_ms\n1,1,p,10,123,2,B01,inferred,2026-01-01T00:00:01.500Z,500\n')
        deadlines=[dict(part='p',line=i,ready_low_utc=self.at(-20).isoformat(),ready_high_utc=self.at(20).isoformat()) for i in ('10','11')]
        self.assertEqual(dict(evaluate(archive,deadlines,io.StringIO())),{'inside_all_queue_windows':1,'no_input_record':1})
if __name__=='__main__':
    unittest.main()
