from __future__ import annotations

import math


WGS84_A = 6_378_137.0
WGS84_F = 1.0 / 298.257_223_563
WGS84_E2 = WGS84_F * (2.0 - WGS84_F)

GRS80_A = 6_378_137.0
GRS80_F = 1.0 / 298.257_222_101
EPSG5186_LATITUDE_OF_ORIGIN_DEG = 38.0
EPSG5186_CENTRAL_MERIDIAN_DEG = 127.0
EPSG5186_SCALE_FACTOR = 1.0
EPSG5186_FALSE_EASTING_M = 200_000.0
EPSG5186_FALSE_NORTHING_M = 600_000.0


def geodetic_to_ecef(latitude_deg: float, longitude_deg: float, altitude_m: float) -> tuple[float, float, float]:
    """Convert WGS84 geodetic coordinates to Earth-centered Earth-fixed metres."""

    latitude = math.radians(latitude_deg)
    longitude = math.radians(longitude_deg)
    sin_latitude = math.sin(latitude)
    cos_latitude = math.cos(latitude)
    prime_vertical = WGS84_A / math.sqrt(1.0 - WGS84_E2 * sin_latitude * sin_latitude)
    x = (prime_vertical + altitude_m) * cos_latitude * math.cos(longitude)
    y = (prime_vertical + altitude_m) * cos_latitude * math.sin(longitude)
    z = (prime_vertical * (1.0 - WGS84_E2) + altitude_m) * sin_latitude
    return x, y, z


def geodetic_to_enu(
    latitude_deg: float,
    longitude_deg: float,
    altitude_m: float,
    origin_latitude_deg: float,
    origin_longitude_deg: float,
    origin_altitude_m: float,
) -> tuple[float, float, float]:
    """Convert WGS84 coordinates to local East-North-Up metres."""

    x, y, z = geodetic_to_ecef(latitude_deg, longitude_deg, altitude_m)
    origin_x, origin_y, origin_z = geodetic_to_ecef(
        origin_latitude_deg, origin_longitude_deg, origin_altitude_m
    )
    dx, dy, dz = x - origin_x, y - origin_y, z - origin_z
    latitude = math.radians(origin_latitude_deg)
    longitude = math.radians(origin_longitude_deg)
    sin_latitude, cos_latitude = math.sin(latitude), math.cos(latitude)
    sin_longitude, cos_longitude = math.sin(longitude), math.cos(longitude)

    east = -sin_longitude * dx + cos_longitude * dy
    north = (
        -sin_latitude * cos_longitude * dx
        - sin_latitude * sin_longitude * dy
        + cos_latitude * dz
    )
    up = (
        cos_latitude * cos_longitude * dx
        + cos_latitude * sin_longitude * dy
        + sin_latitude * dz
    )
    return east, north, up


def geodetic_to_epsg5186(latitude_deg: float, longitude_deg: float) -> tuple[float, float]:
    """Project KGD2002/WGS84 coordinates to EPSG:5186 easting and northing metres.

    KGD2002 and WGS84 are treated as coincident for this local visualization workflow.
    The implementation uses the EPSG Transverse Mercator parameters on the GRS80 ellipsoid.
    """

    eccentricity_squared = GRS80_F * (2.0 - GRS80_F)
    second_eccentricity_squared = eccentricity_squared / (1.0 - eccentricity_squared)
    latitude = math.radians(latitude_deg)
    longitude = math.radians(longitude_deg)
    latitude_origin = math.radians(EPSG5186_LATITUDE_OF_ORIGIN_DEG)
    longitude_origin = math.radians(EPSG5186_CENTRAL_MERIDIAN_DEG)

    sin_latitude = math.sin(latitude)
    cos_latitude = math.cos(latitude)
    tangent = math.tan(latitude)
    prime_vertical = GRS80_A / math.sqrt(1.0 - eccentricity_squared * sin_latitude**2)
    t = tangent**2
    c = second_eccentricity_squared * cos_latitude**2
    a = cos_latitude * (longitude - longitude_origin)

    def meridional_arc(angle: float) -> float:
        e2 = eccentricity_squared
        e4 = e2**2
        e6 = e2**3
        return GRS80_A * (
            (1.0 - e2 / 4.0 - 3.0 * e4 / 64.0 - 5.0 * e6 / 256.0) * angle
            - (3.0 * e2 / 8.0 + 3.0 * e4 / 32.0 + 45.0 * e6 / 1024.0) * math.sin(2.0 * angle)
            + (15.0 * e4 / 256.0 + 45.0 * e6 / 1024.0) * math.sin(4.0 * angle)
            - (35.0 * e6 / 3072.0) * math.sin(6.0 * angle)
        )

    meridian = meridional_arc(latitude)
    meridian_origin = meridional_arc(latitude_origin)
    easting = EPSG5186_FALSE_EASTING_M + EPSG5186_SCALE_FACTOR * prime_vertical * (
        a
        + (1.0 - t + c) * a**3 / 6.0
        + (5.0 - 18.0 * t + t**2 + 72.0 * c - 58.0 * second_eccentricity_squared) * a**5 / 120.0
    )
    northing = EPSG5186_FALSE_NORTHING_M + EPSG5186_SCALE_FACTOR * (
        meridian
        - meridian_origin
        + prime_vertical
        * tangent
        * (
            a**2 / 2.0
            + (5.0 - t + 9.0 * c + 4.0 * c**2) * a**4 / 24.0
            + (61.0 - 58.0 * t + t**2 + 600.0 * c - 330.0 * second_eccentricity_squared)
            * a**6
            / 720.0
        )
    )
    return easting, northing
