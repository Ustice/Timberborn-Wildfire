import unittest

from bucket_pixels import BACK, GOLD, WATER, check_frame


def picture(*buckets):
    image = bytearray(160 * 60 * 3)
    for left, full in buckets:
        for y in range(8, 50):
            for x in range(left, left + 37):
                if x < 0 or x >= 160:
                    continue
                # Include the dark face, gold handle and a blue center only on full pails.
                ink = GOLD if 15 <= y < 21 else WATER if full and 27 <= y < 35 else BACK
                start = 3 * (160 * y + x)
                image[start:start + 3] = ink
    return image


class BucketPixelsTest(unittest.TestCase):
    def test_two_nearby_runners_keep_their_own_bucket(self):
        frame = picture((33, True), (77, False))
        check_frame(frame, 160, empty=1, full=1)
        with self.assertRaises(ValueError):
            check_frame(frame, 160, empty=2, full=0)

    def test_blank_stale_or_clipped_shots_do_not_prove_a_delivery(self):
        check_frame(picture(), 160, empty=0, full=0)
        for frame in (picture(), picture((50, False)), picture((-15, True)), picture((30, True), (85, True))):
            with self.assertRaises(ValueError):
                check_frame(frame, 160, empty=0, full=1)

    def test_blue_rim_without_water_inside_is_not_a_full_bucket(self):
        frame = picture((45, True))
        for y in range(27, 35):
            start = 3 * (160 * y + 59)
            frame[start:start + 27] = BACK * 9
        with self.assertRaises(ValueError):
            check_frame(frame, 160, empty=0, full=1)

    def test_isolated_matching_pixels_do_not_create_a_bucket(self):
        frame = picture()
        frame[:9] = GOLD + WATER + BACK
        check_frame(frame, 160, empty=0, full=0)
