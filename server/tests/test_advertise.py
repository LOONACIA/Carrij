from voxt_server.advertise import lan_ipv4_addresses, pick_addresses


def test_prefers_private_lan_over_vpn():
    assert pick_addresses(["127.0.0.1", "100.64.25.71", "192.168.0.149"]) == ["192.168.0.149"]
    assert pick_addresses(["10.0.0.2", "172.20.1.1", "10.0.0.2"]) == ["10.0.0.2", "172.20.1.1"]


def test_falls_back_to_other_addresses():
    assert pick_addresses(["127.0.0.1", "169.254.1.1", "100.64.25.71"]) == ["100.64.25.71"]
    assert pick_addresses(["127.0.0.1"]) == []


def test_bound_host_is_used_as_is():
    assert lan_ipv4_addresses("192.168.0.9") == ["192.168.0.9"]


def test_dns_sd_command():
    from voxt_server.advertise import DnsSdAdvertiser

    a = DnsSdAdvertiser("맥미니", "ab12", 8765, {"v": "0.1.0", "model": "2.0"})
    assert a.command() == ["dns-sd", "-R", "맥미니", "_voxt._tcp", "local", "8765", "id=ab12", "v=0.1.0", "model=2.0"]
