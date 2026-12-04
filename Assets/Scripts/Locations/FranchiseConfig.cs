using UnityEngine;

[CreateAssetMenu(menuName = "Coffee/Franchise Config")]
public class FranchiseConfig : ScriptableObject
{
    [SerializeField, Min(1)] private int _requiredFame = 50;
    [SerializeField, Min(1)] private double _openingCost = 50000;
    [SerializeField, Range(0, 1)] private float _oneEmployeeEfficiency = 0.25f;
    [SerializeField, Range(0, 1)] private float _twoEmployeeEfficiency = 0.45f;
    [SerializeField, Range(0, 1)] private float _threeEmployeeEfficiency = 0.60f;
    [SerializeField, Min(0)] private int _offlineCapSeconds = 28800;
    [SerializeField] private CMData _starterMachine;
    public int RequiredFame => _requiredFame;
    public double OpeningCost => _openingCost;
    public float EmployeeEfficiency(int count) => count <= 0 ? 0 : count == 1 ? _oneEmployeeEfficiency : count == 2 ? _twoEmployeeEfficiency : _threeEmployeeEfficiency;
    public int OfflineCapSeconds => _offlineCapSeconds;
    public CMData StarterMachine => _starterMachine;
    public bool IsValid => _requiredFame > 0 && _openingCost > 0 && !double.IsNaN(_openingCost) && !double.IsInfinity(_openingCost) &&
        _oneEmployeeEfficiency >= 0 && _oneEmployeeEfficiency <= _twoEmployeeEfficiency && _twoEmployeeEfficiency <= _threeEmployeeEfficiency &&
        _threeEmployeeEfficiency <= 1 && _offlineCapSeconds >= 0 && _starterMachine != null;
}
