import datetime as dt, io,sys,unittest
from check_ready import classify,evaluate,utc,classify_ground,is_ground
class Ground(unittest.TestCase):
    def setUp(self):
        self.i={'ability_id':'808703687131136','actor_id':'5','fight':'1','setup':'1','method':'inferred',
            'button_id':'B01','clicks_enabled':'1','status':'candidate','letter_summary':'0','queue_ms':'500',
            'event_utc':'2026-01-01T00:00:03Z','log_seen_utc':'2026-01-01T00:00:03.2Z',
            'selection_utc':'2026-01-01T00:00:02.1Z','confirmation_utc':'2026-01-01T00:00:02.8Z',
            'confirmation_kind':'left_click','lookback_ms':'2000','part':'p','line':'5'}
        self.a=utc(self.i['selection_utc'])
        self.b=utc(self.i['confirmation_utc'])
        self.spans=[(self.a-dt.timedelta(seconds=2),self.b+dt.timedelta(seconds=1),5)]
        self.times=[self.a]
        self.clicks=[self.b]
    def score(self,ms=-100):
        t=self.b+dt.timedelta(milliseconds=ms)
        return classify_ground(self.i,self.i,self.i['event_utc'],t,t,self.spans,self.times,self.clicks)[0]
    def test_legacy(self):
        self.assertEqual(classify(self.i,self.b,self.b,self.spans,self.times)[0],'ground_confirmation_unknown')
        self.assertFalse(is_ground({'ability_id':'3987765465186304'}))
        self.assertTrue(is_ground({'ability_id':'3991184259153922'}))
    def test_early_selection_late_click(self):
        self.assertEqual(self.score(),'ground_candidate_only_seen_after_latest_ready')
    def test_queued(self):self.assertEqual(self.score(100),'ground_candidate_inside_all_queue_windows')
    def test_repeat(self):
        self.i['confirmation_kind']='repeat_key'
        self.times.append(self.b);self.clicks=[]
        self.assertEqual(self.score(),'ground_candidate_only_seen_after_latest_ready')
    def test_unrelated_click(self):
        self.clicks.append(self.a+dt.timedelta(milliseconds=100))
        self.assertEqual(self.score(),'ground_ambiguous')
    def test_absent_raw(self):
        self.clicks=[]
        self.assertEqual(self.score(),'ground_unverified_confirmation')
    def test_off(self):
        self.i['clicks_enabled']='0'
        self.assertEqual(self.score(),'ground_clicks_off')
    def test_coverage(self):
        self.spans=[]
        self.assertEqual(self.score(),'ground_partial_coverage')
    def test_no_alignment(self):
        self.assertEqual(classify_ground(self.i,self.i,'',self.b,self.b,self.spans,self.times,self.clicks)[0],'ground_alignment_required')
    def test_post_log(self):
        self.i['event_utc']='2026-01-01T00:00:02.75Z'
        self.assertEqual(self.score(),'ground_clock_review')
    def test_letter(self):
        self.i['letter_summary']='1'
        self.assertEqual(self.score(),'ground_summary_only')
if __name__=='__main__':
    if len(sys.argv)==1:unittest.main()
    else:
        from pathlib import Path
        for case,expected in [('ok','candidate_only_seen_after_latest_ready'),('key','candidate_only_seen_after_latest_ready'),
            ('post','candidate_only_seen_after_latest_ready'),('off','clicks_off'),('unclear','ambiguous'),
            ('conflict','clock_conflict'),('partial','partial_coverage'),('unknown','selection_unknown'),('overlap','overlapping_targets')]:
            p=Path(sys.argv[1])/'z-ground'/('test-'+case+'.zip')
            d=dict(part='test',line='3',ready_low_utc='2026-12-26T18:00:02.65Z',ready_high_utc='2026-12-26T18:00:02.73Z',activation_local_utc='2026-12-26T18:00:03.16Z')
            c=evaluate(p,[d],io.StringIO())
            assert c['ground_'+expected]==1,(case,c)
        print('Nine full archive checks passed.')
