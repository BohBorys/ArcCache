// Compiled into an isolated copy of DriverProbe.cpp by Build.ps1.
// Inspect only a read-only snapshot. No game code, shader dispatch or uploads.
#include <fstream>
static UINT word(const unsigned char* p) {
    UINT v;
    memcpy(&v,p,4);
    return v;
}

struct Shader {
    const unsigned char *data, *psv;
    UINT size, psvSize, stage;
};
static bool inspect(const unsigned char* p, size_t remaining, Shader& sh) {
    if (remaining < 36 || memcmp(p,"DXBC",4)) return false;
    UINT len=word(p+24), count=word(p+28);
    if (len>remaining || count>64 || len<32+4*count) return false;
    sh={p,nullptr,len,0,~0u};
    for (UINT i=0;i<count;i++) {
        UINT off=word(p+32+4*i);
        if (off<32+count*4 || off>len-8) return false;
        auto part=p+off;
        UINT n=word(part+4);
        if (n>len-off-8) return false;
        if (!memcmp(part,"DXIL",4)) {
            if (n<24 || memcmp(part+16,"DXIL",4) || n/4!=word(part+12)) return false;
            sh.stage=word(part+8)>>16;
        }
        if (!memcmp(part,"PSV0",4)) {sh.psv=part+8;sh.psvSize=n;}
    }
    return sh.stage!=~0u;
}

// Infer a compatible descriptor layout from DXC PSV0. The game's actual
// root signature may differ even when this PSO is accepted.
static HRESULT createCompute(ID3D12Device* device,const Shader& sh,size_t offset,bool reload) {
    auto p=sh.psv;
    if (!p || sh.psvSize<12 || word(p)>sh.psvSize-12) return E_INVALIDARG;
    UINT pos=4+word(p), count=word(p+pos), stride=word(p+pos+4);
    pos+=8;
    if (count>64 || stride<16 || count>(sh.psvSize-pos)/stride) return E_INVALIDARG;
    D3D12_DESCRIPTOR_RANGE ranges[64]={};
    D3D12_ROOT_PARAMETER params[64]={};
    for (UINT i=0;i<count;i++) {
        auto b=p+pos+i*stride;
        UINT type=word(b), low=word(b+8), high=word(b+12);
        if (type<1 || type>9 || low>high) return E_INVALIDARG;
        auto& r=ranges[i];
        r.RangeType=type==1?D3D12_DESCRIPTOR_RANGE_TYPE_SAMPLER:
            type==2?D3D12_DESCRIPTOR_RANGE_TYPE_CBV:
            type<=5?D3D12_DESCRIPTOR_RANGE_TYPE_SRV:D3D12_DESCRIPTOR_RANGE_TYPE_UAV;
        r.RegisterSpace=word(b+4);
        r.BaseShaderRegister=low;
        r.NumDescriptors=high==UINT_MAX?UINT_MAX:high-low+1;
        params[i].ParameterType=D3D12_ROOT_PARAMETER_TYPE_DESCRIPTOR_TABLE;
        params[i].DescriptorTable={1,&r};
    }
    D3D12_ROOT_SIGNATURE_DESC desc={};
    desc.NumParameters=count;
    desc.pParameters=params;
    ComPtr<ID3DBlob> serialized, errors;
    HRESULT hr=D3D12SerializeRootSignature(&desc,D3D_ROOT_SIGNATURE_VERSION_1,&serialized,&errors);
    if (FAILED(hr)) return hr;
    ComPtr<ID3D12RootSignature> root;
    hr=device->CreateRootSignature(0,serialized->GetBufferPointer(),serialized->GetBufferSize(),IID_PPV_ARGS(&root));
    if (FAILED(hr)) return hr;
    D3D12_COMPUTE_PIPELINE_STATE_DESC pipeline={};
    pipeline.pRootSignature=root.Get();
    pipeline.CS={sh.data,sh.size};
    ComPtr<ID3D12PipelineState> state;
    // Private PSO blobs are only for this probe and its current snapshot.
    const auto path=std::string("probe-pso/")+std::to_string(offset)+".bin";
    std::vector<char> cached;
    if(reload){
        std::ifstream file(path,std::ios::binary|std::ios::ate);
        auto n=file.tellg();
        if(n<=0 || n>64*1024*1024) return E_FAIL;
        cached.resize(static_cast<size_t>(n));
        file.seekg(0);
        if(!file.read(cached.data(),cached.size())) return E_FAIL;
        pipeline.CachedPSO={cached.data(),cached.size()};
    }
    hr=device->CreateComputePipelineState(&pipeline,IID_PPV_ARGS(&state));
    if(FAILED(hr) || reload) return hr;
#ifdef OFFLINE_DRIVER_ONLY
    return hr;
#else
    ComPtr<ID3DBlob> blob;
    hr=state->GetCachedBlob(&blob);
    if(FAILED(hr)) return hr;
    if(!blob || !blob->GetBufferSize()) return E_FAIL;
    std::ofstream out(path,std::ios::binary);
    out.write(static_cast<const char*>(blob->GetBufferPointer()),blob->GetBufferSize());
    out.close();
    return out?S_OK:E_FAIL;
#endif
}

static int probe(ID3D12Device* device,bool reload=false) {
#ifdef OFFLINE_DRIVER_ONLY
    // Repeat the same descriptors without supplying a private D3D12 cached blob.
    reload=false;
#endif
    std::ifstream input("snapshot.mdb",std::ios::binary|std::ios::ate);
    auto size=input.tellg();
    if (size<=0 || size>1024*1024*1024) return 14;
    std::vector<unsigned char> bytes(static_cast<size_t>(size));
    input.seekg(0);
    if (!input.read((char*)bytes.data(),bytes.size())) return 15;
    std::map<UINT,UINT> counts;
    unsigned attempted=0, accepted=0, rejected=0;
    for(size_t i=0;i+32<=bytes.size();i++) {
        if (memcmp(bytes.data()+i,"DXBC",4)) continue;
        Shader sh{};
        if(!inspect(bytes.data()+i,bytes.size()-i,sh)){ rejected++;continue; }
        counts[sh.stage]++;
        if (sh.stage==5 && device) {
            LARGE_INTEGER start,stop,hz;
            QueryPerformanceFrequency(&hz);
            QueryPerformanceCounter(&start);
            HRESULT hr=createCompute(device,sh,i,reload);
            QueryPerformanceCounter(&stop);
            std::wcout<<L"PSO elapsed us "<<(stop.QuadPart-start.QuadPart)*1000000/hz.QuadPart<<L" ";
            std::wcout<<L"CS offset "<<i<<L" HRESULT 0x"<<std::hex<<(UINT)hr<<std::dec<<std::endl;
            attempted++;
            if(SUCCEEDED(hr)) accepted++;
        }
        i+=sh.size-1;
    }
    for(auto& kv:counts) std::wcout<<L"DXIL stage "<<kv.first<<L" count "<<kv.second<<std::endl;
    std::wcout<<L"Invalid candidates "<<rejected<<L", compute PSOs "<<accepted<<L"/"<<attempted<<std::endl;
    return device && (!attempted || attempted!=accepted)?16:0;
}
