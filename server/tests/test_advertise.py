from voxt_server.advertise import pick_addresses


def test_prefers_private_lan_over_vpn():
    assert pick_addresses(["127.0.0.1", "100.64.0.5", "192.168.0.10"]) == ["192.168.0.10"]
    assert pick_addresses(["10.0.0.2", "172.20.1.1", "10.0.0.2"]) == ["10.0.0.2", "172.20.1.1"]


def test_falls_back_to_other_addresses():
    assert pick_addresses(["127.0.0.1", "169.254.1.1", "100.64.0.5"]) == ["100.64.0.5"]
    assert pick_addresses(["127.0.0.1"]) == []
