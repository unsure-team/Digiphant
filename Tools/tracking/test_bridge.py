import unittest
from types import SimpleNamespace
import argparse
from bridge import (PerformerTracker, builtin_camera_index, camera_choice, extract_features, mouth_open,
                    requested_count)


class TrackingTests(unittest.TestCase):
    def test_roles_survive_detection_reordering_and_dropout(self):
        t = PerformerTracker(3)
        self.assertEqual(t.assign([(.8, .5), (.2, .5)]), {})
        self.assertEqual(t.assign([(.8, .5), (.2, .5), (.5, .5)]), {1: 1, 2: 2, 3: 0})
        self.assertEqual(t.assign([(.51, .5), (.81, .5), (.21, .5)]), {1: 2, 2: 0, 3: 1})
        self.assertEqual(t.assign([(.52, .5), (.22, .5)]), {1: 1, 2: 0})
        self.assertEqual(t.assign([(.82, .5)]), {3: 0})

    def test_ambiguous_assignment_is_rejected(self):
        t = PerformerTracker(3)
        t.assign([(.2, .5), (.4, .5), (.8, .5)])
        self.assertEqual(t.assign([(.3, .5), (.8, .5)]), {})
        t.reset()
        self.assertIsNone(t.positions)

    def test_one_and_two_people_with_extra_bystanders(self):
        for count in (1, 2):
            t = PerformerTracker(count)
            assigned = t.assign([(.8, .5), (.2, .5), (.5, .5)])
            self.assertEqual(len(assigned), count)
            self.assertEqual(assigned[1], 1)
            self.assertEqual(t.assign([(.21, .5)]), {1: 0})

    def test_count_request_validation(self):
        for count in (1, 2, 3, 4):
            self.assertEqual(requested_count('{"version":1,"performerCount":%d}' % count), count)
        for data in ('null', '[]', 'bad', '{"version":1,"performerCount":0}',
                     '{"version":1,"performerCount":5}', '{"version":1,"performerCount":true}',
                     '{"version":1,"performerCount":"2"}', '{"version":2,"performerCount":2}'):
            self.assertIsNone(requested_count(data))

    def test_four_people(self):
        t = PerformerTracker(4)
        self.assertEqual(len(t.assign([(.1, .5), (.35, .5), (.6, .5), (.85, .5)])), 4)
        self.assertEqual(t.assign([]), {})

    def test_upper_body_works_with_no_visible_lower_body(self):
        points = [SimpleNamespace(x=.5, y=.5, presence=0., visibility=0.) for _ in range(33)]
        for i, xy in {11:(.4,.3), 12:(.6,.3), 15:(.3,.5), 16:(.7,.5)}.items():
            points[i] = SimpleNamespace(x=xy[0], y=xy[1], presence=1., visibility=1.)
        center, baseline, confidence = extract_features(points, True)
        self.assertEqual(center, (.5, .3))
        self.assertEqual(confidence, [1.] * 6)
        self.assertEqual(extract_features(points)[2][4], 0.)
        points[15].y -= .1
        _, raised, _ = extract_features(points, True)
        self.assertGreater(raised[0], baseline[0])
        self.assertEqual(raised[0], raised[2])
        self.assertEqual(raised[1], raised[3])
        points[11].y -= .05
        self.assertLess(extract_features(points, True)[1][4], baseline[4])
        points[15].visibility = 0.
        _, _, confidence = extract_features(points, True)
        self.assertEqual(confidence, [0., 1., 0., 1., 1., 0.])

    def test_features_are_translation_and_scale_invariant(self):
        points = [SimpleNamespace(x=.5, y=.5, presence=1., visibility=1.) for _ in range(33)]
        for i, xy in {11:(.4,.3),12:(.6,.3),23:(.4,.6),24:(.6,.6),15:(.2,.1),16:(.8,.2),27:(.4,.9),28:(.6,.9)}.items():
            points[i].x, points[i].y = xy
        _, first, _ = extract_features(points)
        for p in points:
            p.x = p.x * .5 + .1
            p.y = p.y * .5 + .2
        _, second, _ = extract_features(points)
        for a, b in zip(first, second):
            self.assertAlmostEqual(a, b)
        points[15].visibility = .1
        _, _, confidence = extract_features(points)
        self.assertEqual(confidence[0], .1)
        self.assertEqual(confidence[1], 1.)



class MouthOpenTest(unittest.TestCase):
    """mouth_open takes the widest jawOpen among all faces (anyone can trumpet) and clamps it."""
    @staticmethod
    def _shapes(jaw):
        return [SimpleNamespace(category_name='mouthSmileLeft', score=.9),
                SimpleNamespace(category_name='jawOpen', score=jaw)]

    def test_widest_mouth_and_clamp(self):
        result = SimpleNamespace(face_blendshapes=[self._shapes(.2), self._shapes(1.4), self._shapes(.6)])
        self.assertEqual(mouth_open(result), 1.0)
        result = SimpleNamespace(face_blendshapes=[self._shapes(.2), self._shapes(.65)])
        self.assertAlmostEqual(mouth_open(result), .65)

    def test_no_face(self):
        self.assertIsNone(mouth_open(SimpleNamespace(face_landmarks=[], face_blendshapes=[])))



class CameraChoiceTest(unittest.TestCase):
    BUILT_IN = ('6C707041-05AC-0011-0003-000000000001', 'AVCaptureDeviceTypeBuiltInWideAngleCamera', 'MacBook Air Camera')
    IPHONE = ('2A3F9C10-0000-0000-0000-0000000000AA', 'AVCaptureDeviceTypeContinuityCamera', 'iPhone Camera')
    USB = ('0x1420000046d0825', 'AVCaptureDeviceTypeExternal', 'USB Webcam')

    def test_built_in_camera_is_found_after_an_iphone_in_opencv_order(self):
        # OpenCV sorts by uniqueID, so the iPhone is camera 0 here and the Mac's camera is camera 1.
        self.assertEqual(builtin_camera_index([self.BUILT_IN, self.IPHONE]), 1)
        self.assertEqual(builtin_camera_index([self.IPHONE, self.USB, self.BUILT_IN]), 2)

    def test_built_in_camera_alone_and_missing(self):
        self.assertEqual(builtin_camera_index([self.BUILT_IN]), 0)
        self.assertIsNone(builtin_camera_index([self.IPHONE, self.USB]))
        self.assertIsNone(builtin_camera_index([]))

    def test_camera_argument(self):
        self.assertEqual(camera_choice('auto'), 'auto')
        self.assertEqual(camera_choice('2'), 2)
        for bad in ('9', '-1', 'iphone'):
            with self.assertRaises(argparse.ArgumentTypeError):
                camera_choice(bad)


if __name__ == '__main__':
    unittest.main()

